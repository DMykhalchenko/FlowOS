// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Messenger.Application;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using FlowOS.Modules.Messenger.Infrastructure.Webhook;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Messenger.Infrastructure;

// The inbound-webhook entry point (#3858) — does not exist for Messenger before this issue, unlike
// Telegram's per-tenant bot webhook. Mirrors TelegramWebhookProcessor's shape: parse, resolve, dispatch.
//
// Verification (DEC-065, HMAC-SHA256 over the raw body) happens in the Web endpoint BEFORE this runs —
// this processor trusts the caller to have already rejected an unverified request, same division of
// labour as TelegramWebhookEndpoints verifying the secret header before calling ITelegramWebhookProcessor.
internal sealed class MessengerWebhookProcessor : IMessengerWebhookProcessor
{
    private readonly IMessengerPageConnectionRepository _pages;
    private readonly IMessengerIdentityBindingRepository _bindings;
    private readonly ConsumeMessengerLinkCodeHandler _consumeLinkCode;
    private readonly BindMessengerIdentityHandler _bind;
    private readonly PlatformMessengerInboundHandler _platformInbound;
    private readonly PlatformMessengerOptions _platformOptions;
    private readonly ILogger<MessengerWebhookProcessor> _logger;

    public MessengerWebhookProcessor(
        IMessengerPageConnectionRepository pages,
        IMessengerIdentityBindingRepository bindings,
        ConsumeMessengerLinkCodeHandler consumeLinkCode,
        BindMessengerIdentityHandler bind,
        PlatformMessengerInboundHandler platformInbound,
        PlatformMessengerOptions platformOptions,
        ILogger<MessengerWebhookProcessor> logger)
    {
        _pages = pages;
        _bindings = bindings;
        _consumeLinkCode = consumeLinkCode;
        _bind = bind;
        _platformInbound = platformInbound;
        _platformOptions = platformOptions;
        _logger = logger;
    }

    public async Task ProcessAsync(string rawJson, CancellationToken cancellationToken)
    {
        MetaMessengerWebhookPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<MetaMessengerWebhookPayload>(rawJson);
        }
        catch (JsonException)
        {
            return;
        }

        if (payload?.Entry is null)
            return;

        var surface = payload.Object switch
        {
            "page" => MessengerSurface.Facebook,
            "instagram" => MessengerSurface.Instagram,
            _ => (MessengerSurface?)null,
        };

        if (surface is null)
            return;

        foreach (var entry in payload.Entry)
        {
            if (entry.Messaging is null)
                continue;

            var pageId = new MetaPageId(entry.Id);

            // The FlowOS-operated platform account is tried FIRST (#7121, DEC-167): it has no tenant, so it
            // must never reach the cross-tenant studio lookup below.
            if (_platformOptions.IsPlatformAccountId(surface.Value, entry.Id))
            {
                if (!_platformOptions.IsConfigured(surface.Value))
                {
                    _logger.LogError(
                        "Messenger webhook: {Surface} account {PageId} is the platform account but its configuration "
                        + "is incomplete; the entry was dropped, NOT routed to the studio path.", surface, entry.Id);
                    continue;
                }

                await ProcessPlatformEntryAsync(entry, pageId, surface.Value, cancellationToken).ConfigureAwait(false);
                continue;
            }

            // Tenant is resolved HERE, from the entry's own Page/IG account id — see
            // IMessengerPageConnectionRepository.FindByPageIdAcrossTenantsAsync for why this is the one
            // deliberate cross-tenant lookup. No live connection for this Page means FlowOS cannot name
            // a tenant to bind against at all — an honest failure, not a silent no-op (mirrors the
            // existing "studio has no working bot" pattern), logged and skipped rather than guessed at.
            var page = await _pages
                .FindByPageIdAcrossTenantsAsync(pageId, surface.Value, cancellationToken)
                .ConfigureAwait(false);

            if (page is null)
            {
                _logger.LogWarning(
                    "Messenger webhook: no live page connection for {PageId}/{Surface}; entry skipped.",
                    entry.Id, surface);
                continue;
            }

            foreach (var messaging in entry.Messaging)
            {
                if (messaging.Sender?.Id is not { Length: > 0 } pageScopedUserId)
                    continue;

                var refCode = messaging.Referral?.Ref ?? messaging.Postback?.Referral?.Ref;

                var actorId = refCode is { Length: > 0 }
                    ? await _consumeLinkCode
                        .HandleAsync(new ConsumeMessengerLinkCodeCommand(page.TenantId, refCode), cancellationToken)
                        .ConfigureAwait(false)
                    : null;

                var existing = await _bindings
                    .FindAsync(page.TenantId, pageId, surface.Value, pageScopedUserId, cancellationToken)
                    .ConfigureAwait(false);

                // BindMessengerIdentityHandler refuses an already-Active binding outright (#2685's
                // one-active-binding-per-person rule) — call it only when there is something to
                // change: a first-ever contact, or a fresh code correlating a non-Active binding.
                // Mirrors TelegramBotStartCommandHandler's identical guard for the identical reason.
                var binding = existing is null || (actorId is not null && existing.Status != MessengerBindingStatus.Active)
                    ? await _bind
                        .HandleAsync(
                            new BindMessengerIdentityCommand(
                                page.TenantId, pageId, surface.Value, pageScopedUserId, actorId,
                                DisplayName: null, LocaleCode: null),
                            cancellationToken)
                        .ConfigureAwait(false)
                    : existing;

                if (binding is not null && messaging.Message is not null)
                {
                    binding.UpdateLastMessageSeen();
                    await _bindings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }
            }
        }
    }

    private async Task ProcessPlatformEntryAsync(
        MetaMessengerWebhookEntry entry, MetaPageId pageId, MessengerSurface surface, CancellationToken cancellationToken)
    {
        foreach (var messaging in entry.Messaging!)
        {
            if (messaging.Sender?.Id is not { Length: > 0 } pageScopedUserId)
                continue;

            var command = new PlatformMessengerInboundCommand(
                surface, pageId, pageScopedUserId,
                messaging.Referral?.Ref ?? messaging.Postback?.Referral?.Ref,
                IsMessage: messaging.Message is not null);

            try
            {
                var result = await _platformInbound.HandleAsync(command, cancellationToken).ConfigureAwait(false);
                if (result == PlatformMessengerInboundResult.Rejected)
                {
                    _logger.LogWarning(
                        "Messenger platform webhook: inbound on {Surface} was rejected; nothing was bound.", surface);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // PER EVENT, never per batch: one bad event must not fail the whole payload, because Meta then
                // redelivers all of it and every other person's event is blocked behind this one. The commonest
                // cause is a redelivery racing the first delivery (xmin row match, unique index) — the first
                // already did the work, so dropping is right. The failed entities are discarded so the next
                // event's save does not retry them.
                _platformInbound.DiscardUnsavedChanges();
                _logger.LogWarning(ex,
                    "Messenger platform webhook: an inbound event on {Surface} failed ({Kind}); event dropped.",
                    surface, ex is DbUpdateException ? "concurrent update" : ex.GetType().Name);
            }
        }
    }
}

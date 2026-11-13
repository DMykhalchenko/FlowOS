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
            _logger.LogWarning("Messenger webhook: the body is not a valid payload ({Length} chars); nothing processed.", rawJson.Length);
            return;
        }

        if (payload?.Entry is null)
        {
            _logger.LogInformation("Messenger webhook: no entries in the payload (object {Object}); nothing processed.", payload?.Object);
            return;
        }

        var surface = payload.Object switch
        {
            "page" => MessengerSurface.Facebook,
            "instagram" => MessengerSurface.Instagram,
            _ => (MessengerSurface?)null,
        };

        if (surface is null)
        {
            _logger.LogInformation("Messenger webhook: object {Object} is neither a page nor an instagram account; nothing processed.", payload.Object);
            return;
        }

        _logger.LogInformation("Messenger webhook: {Surface} payload with {Entries} entr(ies).", surface, payload.Entry.Count);

        foreach (var entry in payload.Entry)
        {
            if (entry.Messaging is null)
            {
                _logger.LogInformation("Messenger webhook: entry {PageId}/{Surface} carries no messaging events; skipped.", entry.Id, surface);
                continue;
            }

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

                _logger.LogInformation(
                    "Messenger webhook: entry {PageId}/{Surface} is the platform account; {Events} event(s).", entry.Id, surface, entry.Messaging.Count);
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

            _logger.LogInformation(
                "Messenger webhook: entry {PageId}/{Surface} belongs to a studio connection; {Events} event(s).", entry.Id, surface, entry.Messaging.Count);

            foreach (var messaging in entry.Messaging)
            {
                LogEventShape(messaging, entry.Id, surface.Value);

                if (messaging.Sender?.Id is not { Length: > 0 } pageScopedUserId)
                {
                    _logger.LogInformation("Messenger webhook: an event on {PageId}/{Surface} has no sender; skipped.", entry.Id, surface);
                    continue;
                }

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

                _logger.LogInformation(
                    "Messenger webhook: studio event on {PageId}/{Surface}: code {HasCode}, person found {HasActor}, binding {Status}.",
                    entry.Id, surface, refCode is { Length: > 0 }, actorId is not null, binding?.Status);

                if (binding is not null && messaging.Message is not null)
                {
                    binding.UpdateLastMessageSeen();
                    await _bindings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                }
            }
        }
    }

    // The SHAPE of one event, never its content: which parts it carries and which keys Meta added that FlowOS does not read.
    // A person's pairing code that never arrived could not otherwise be told apart from one that arrived somewhere unexpected.
    private void LogEventShape(MetaMessagingEvent messaging, string pageId, MessengerSurface surface) =>
        _logger.LogInformation(
            "Messenger webhook: event shape on {PageId}/{Surface}: referral {HasReferral} ({ReferralSource}/{ReferralType}), "
            + "postback {HasPostback}, message {HasMessage}, other keys [{OtherKeys}], message keys [{MessageKeys}].",
            pageId, surface, messaging.Referral is not null, messaging.Referral?.Source, messaging.Referral?.Type,
            messaging.Postback is not null, messaging.Message is not null,
            KeyNames(messaging.OtherKeys), KeyNames(messaging.Message?.OtherKeys));

    private static string KeyNames(IReadOnlyDictionary<string, System.Text.Json.JsonElement>? keys) =>
        keys is null ? string.Empty : string.Join(",", keys.Keys);

    private async Task ProcessPlatformEntryAsync(
        MetaMessengerWebhookEntry entry, MetaPageId pageId, MessengerSurface surface, CancellationToken cancellationToken)
    {
        foreach (var messaging in entry.Messaging!)
        {
            LogEventShape(messaging, entry.Id, surface);

            if (messaging.Sender?.Id is not { Length: > 0 } pageScopedUserId)
            {
                _logger.LogInformation("Messenger platform webhook: an event on {Surface} has no sender; skipped.", surface);
                continue;
            }

            var command = new PlatformMessengerInboundCommand(
                surface, pageId, pageScopedUserId,
                messaging.Referral?.Ref ?? messaging.Postback?.Referral?.Ref,
                IsMessage: messaging.Message is not null);

            try
            {
                var result = await _platformInbound.HandleAsync(command, cancellationToken).ConfigureAwait(false);
                _logger.LogInformation(
                    "Messenger platform webhook: inbound on {Surface}: code {HasCode}, message {IsMessage}, result {Result}.",
                    surface, command.RefCode is { Length: > 0 }, command.IsMessage, result);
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

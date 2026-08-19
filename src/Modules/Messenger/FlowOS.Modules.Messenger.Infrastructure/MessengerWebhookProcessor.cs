// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Messenger.Application;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using FlowOS.Modules.Messenger.Infrastructure.Webhook;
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
    private readonly ILogger<MessengerWebhookProcessor> _logger;

    public MessengerWebhookProcessor(
        IMessengerPageConnectionRepository pages,
        IMessengerIdentityBindingRepository bindings,
        ConsumeMessengerLinkCodeHandler consumeLinkCode,
        BindMessengerIdentityHandler bind,
        ILogger<MessengerWebhookProcessor> logger)
    {
        _pages = pages;
        _bindings = bindings;
        _consumeLinkCode = consumeLinkCode;
        _bind = bind;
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
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Telegram;

// #4513 — the requestContact half of "link a Telegram account without leaving Telegram" (#4501, owner
// verbatim: "absolutely unintuitive connection"). WebApp.requestContact() never returns the phone number
// to the Mini App's own JS — Telegram's own platform docs are explicit that it "only comes back to the
// bot as a server-side update" — so the match has to happen HERE, in the webhook pipeline, not behind
// the mini-app's auth endpoint. Lives in the Web layer, not Telegram.Application, because it reads CRM's
// Client (phone + LinkedActorId) and Telegram must not reference CRM directly (AGENTS.md) — the same
// composition-root reasoning BookingConfirmedNotificationHandler's own header already gives.
public sealed class TelegramContactSharedHandler : ITelegramUpdateHandler
{
    private readonly IClientRepository _clients;
    private readonly GetTelegramIdentityBindingHandler _getBinding;
    private readonly BindTelegramIdentityHandler _bind;
    private readonly INotificationSender _sender;
    private readonly ILogger<TelegramContactSharedHandler> _logger;

    public TelegramContactSharedHandler(
        IClientRepository clients,
        GetTelegramIdentityBindingHandler getBinding,
        BindTelegramIdentityHandler bind,
        INotificationSender sender,
        ILogger<TelegramContactSharedHandler> logger)
    {
        _clients = clients;
        _getBinding = getBinding;
        _bind = bind;
        _sender = sender;
        _logger = logger;
    }

    public TelegramCommandDescriptor? Command => null;

    // Telegram lets a person forward someone ELSE's contact card, not only share their own — ContactUserId
    // is who the card is ABOUT, which is not necessarily who sent it. Only a self-share identifies the
    // sender; a forwarded card proves nothing about who is standing in this chat.
    public bool CanHandle(TelegramUpdate update)
        => update.ContactPhoneNumber is not null
            && update.ContactUserId is not null
            && update.FromUserId is not null
            && update.ContactUserId == update.FromUserId;

    public async Task HandleAsync(TenantId tenantId, TelegramUpdate update, CancellationToken cancellationToken)
    {
        if (update.FromUserId is not { } userId || update.ChatId is not { } chatId
            || update.ContactPhoneNumber is not { } rawPhone)
            return;

        // Telegram redelivers webhooks; a second delivery of the same share must not throw on an
        // already-Active binding the same way TelegramBotStartCommandHandler guards against it for /start.
        var existing = await _getBinding
            .HandleAsync(new GetTelegramIdentityBindingQuery(tenantId, userId), cancellationToken)
            .ConfigureAwait(false);

        if (existing is { Status: TelegramBindingStatus.Active })
            return;

        if (!PhoneNumber.TryCreate(rawPhone, out var phone))
        {
            _logger.LogWarning(
                "Contact share on tenant {TenantId} from Telegram user {UserId} carried an unparseable phone number",
                tenantId.Value, userId);
            return;
        }

        var matches = await _clients.FindByPhoneAsync(tenantId, phone.Value, cancellationToken).ConfigureAwait(false);

        if (matches.Count != 1)
        {
            // Zero or several — an ambiguous match must never guess. The mini app falls back to the web
            // handoff on its own (it re-checks /auth and sees isLinked still false); this is the only
            // place that can say WHICH case it was, so it says it.
            _logger.LogInformation(
                "Contact share on tenant {TenantId} from Telegram user {UserId} matched {MatchCount} clients -- not binding",
                tenantId.Value, userId, matches.Count);
            return;
        }

        var candidate = matches[0];
        if (candidate.LinkedActorId is not { } actorId)
        {
            // Known to the studio, but never registered/logged in to FlowOS -- there is no platform actor
            // to bind Telegram to. Same non-guess as the ambiguous-match case above, different cause.
            _logger.LogInformation(
                "Contact share on tenant {TenantId} from Telegram user {UserId} matched client {ClientId} with no linked platform actor -- not binding",
                tenantId.Value, userId, candidate.Id.Value);
            return;
        }

        await _bind
            .HandleAsync(new BindTelegramIdentityCommand(tenantId, userId, chatId, actorId, null, null), cancellationToken)
            .ConfigureAwait(false);

        // Same confirmation copy as the deep-link path (TelegramBotStartCommandHandler) -- the outcome is
        // identical ("this Telegram account is now bound to a real person"), so it earns the same words.
        await _sender.SendAsync(tenantId, chatId, TelegramTemplateKeys.StartLinked, null, cancellationToken)
            .ConfigureAwait(false);
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Handlers;

public sealed class TelegramBotStartCommandHandler : ITelegramUpdateHandler
{
    private readonly BindTelegramIdentityHandler _bind;
    private readonly GetTelegramIdentityBindingHandler _getBinding;
    private readonly UpdateLastSeenHandler _updateLastSeen;
    private readonly ConsumeTelegramLinkCodeHandler _consumeLinkCode;
    private readonly IssueTelegramBindingAdoptionCodeHandler _issueAdoptionCode;
    private readonly INotificationSender _sender;

    public TelegramBotStartCommandHandler(
        BindTelegramIdentityHandler bind,
        GetTelegramIdentityBindingHandler getBinding,
        UpdateLastSeenHandler updateLastSeen,
        ConsumeTelegramLinkCodeHandler consumeLinkCode,
        IssueTelegramBindingAdoptionCodeHandler issueAdoptionCode,
        INotificationSender sender)
    {
        _bind = bind;
        _getBinding = getBinding;
        _updateLastSeen = updateLastSeen;
        _consumeLinkCode = consumeLinkCode;
        _issueAdoptionCode = issueAdoptionCode;
        _sender = sender;
    }

    // «/start» AND «/start <payload>» (#2570).
    //
    // It used to match the exact string "/start" only — so a Telegram DEEP LINK, which is delivered as
    // "/start <payload>", was not handled at all. The payload is the whole point: it is the only thing
    // that says WHICH PERSON is connecting. Without it every binding was created with a null ClientId,
    // `Activate(clientId)` was never reachable, and therefore no notification could ever be delivered to
    // anyone — including someone who found the bot on their own.
    public TelegramCommandDescriptor? Command =>
        new("start", "Підключити цей Telegram до FlowOS");

    public bool CanHandle(TelegramUpdate update)
    {
        var text = update.MessageText?.Trim();
        if (text is null)
            return false;

        return text.Equals(StartCommand, StringComparison.OrdinalIgnoreCase)
            || text.StartsWith(StartCommand + " ", StringComparison.OrdinalIgnoreCase);
    }

    private const string StartCommand = "/start";

    private static string? PayloadOf(TelegramUpdate update)
    {
        var text = update.MessageText?.Trim();
        if (text is null || text.Length <= StartCommand.Length)
            return null;

        var payload = text[StartCommand.Length..].Trim();
        return string.IsNullOrWhiteSpace(payload) ? null : payload;
    }

    public async Task HandleAsync(TenantId tenantId, TelegramUpdate update, CancellationToken cancellationToken)
    {
        if (update.FromUserId is not { } userId || update.ChatId is not { } chatId)
            return;

        // #4503 — a private notification chat must be bound only from a chat that belongs to exactly
        // the bound person. The bot's can_join_groups default makes it reachable in a group without any
        // FlowOS setting, and this chat's id is exactly what would become the binding's TelegramChatId
        // below — every one of that person's booking and payment notifications delivered in front of
        // whoever else is in the group. Refuse before touching the link-code or the binding at all,
        // regardless of what payload (if any) rode along with this /start.
        if (update.ChatType is not null and not "Private")
        {
            await _sender.SendAsync(tenantId, chatId, TelegramTemplateKeys.StartWrongChatType, null, cancellationToken);
            return;
        }

        // The deep link's one-time code, redeemed here. Null when the person just messaged the bot with a
        // bare /start, or when the code is unknown / expired / already used — in which case we bind
        // nobody to them, exactly as before. A bad code must never produce a binding.
        var actorId = PayloadOf(update) is { } payload
            ? await _consumeLinkCode.HandleAsync(new ConsumeTelegramLinkCodeCommand(tenantId, payload), cancellationToken)
            : null;

        var existing = await _getBinding.HandleAsync(
            new GetTelegramIdentityBindingQuery(tenantId, userId), cancellationToken);

        string templateKey;
        string? userLocale = null;

        if (existing is null)
        {
            await _bind.HandleAsync(
                new BindTelegramIdentityCommand(tenantId, userId, chatId, actorId, null, null),
                cancellationToken);

            // With a person behind it the binding is ACTIVE and can actually receive; without one it stays
            // Pending and is still a recipient of nothing — so the two cases must not say the same thing.
            templateKey = actorId is null
                ? TelegramTemplateKeys.StartOnboardingPrompt
                : TelegramTemplateKeys.StartLinked;
        }
        else if (actorId is not null && existing.Status != TelegramBindingStatus.Active)
        {
            // They already messaged this bot before (a Pending binding, or one they disconnected), and
            // have now arrived through a real link. THIS is the path that finally reaches the aggregate's
            // Activate/Reconnect — the transitions that make a binding able to receive anything at all.
            //
            // The Active case is deliberately NOT sent here: `BindTelegramIdentityHandler` throws
            // «telegram.binding.already_active» on it, and Telegram redelivers webhooks, so tapping a link
            // twice — or one retry from Telegram's side — would blow up inside the webhook. An already
            // connected person is greeted, not re-bound.
            await _bind.HandleAsync(
                new BindTelegramIdentityCommand(tenantId, userId, chatId, actorId, null, null),
                cancellationToken);

            userLocale = existing.LanguageCode;
            templateKey = TelegramTemplateKeys.StartLinked;
        }
        else
        {
            userLocale = existing.LanguageCode;
            templateKey = existing.Status switch
            {
                TelegramBindingStatus.Active => TelegramTemplateKeys.StartWelcomeBack,
                TelegramBindingStatus.Revoked => TelegramTemplateKeys.StartRevoked,
                _ => TelegramTemplateKeys.StartOnboardingPrompt,
            };
        }

        // #4514 — the onboarding prompt is the ONLY reply that greets a still-Pending binding, so it is
        // the one that carries the adoption code: whoever reads it can now name that exact binding from
        // Notifications settings instead of only via the deep-link/web-handoff routes. Reusing the still-
        // live code from an earlier /start rather than minting a new one on every redelivery/retry.
        IReadOnlyDictionary<string, string>? parameters = null;
        if (templateKey == TelegramTemplateKeys.StartOnboardingPrompt)
        {
            var code = await _issueAdoptionCode.HandleAsync(
                new IssueTelegramBindingAdoptionCodeCommand(tenantId, userId), cancellationToken);
            parameters = new Dictionary<string, string> { ["Code"] = code };
        }

        await _sender.SendAsync(tenantId, chatId, templateKey, userLocale, cancellationToken, parameters);

        await _updateLastSeen.HandleAsync(
            new UpdateLastSeenCommand(tenantId, userId), cancellationToken);
    }
}

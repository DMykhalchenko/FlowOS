// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Handlers;

// DEC-338 / D42-T1 (#7627) — «Взяти місце» under the promoted-from-waitlist notice. The entry id is callback data, which the sender controls:
// the port accepts it only for the bound person's own entry.
public sealed class TelegramTakeSeatHandler : ITelegramUpdateHandler
{
    public const string CallbackPrefix = "waitlist:take:";

    private readonly GetTelegramIdentityBindingHandler _getBinding;
    private readonly UpdateLastSeenHandler _updateLastSeen;
    private readonly INotificationSender _sender;
    private readonly ITelegramBookingPort _bookingPort;

    public TelegramTakeSeatHandler(
        GetTelegramIdentityBindingHandler getBinding,
        UpdateLastSeenHandler updateLastSeen,
        INotificationSender sender,
        ITelegramBookingPort bookingPort)
    {
        _getBinding = getBinding;
        _updateLastSeen = updateLastSeen;
        _sender = sender;
        _bookingPort = bookingPort;
    }

    public bool CanHandle(TelegramUpdate update) =>
        update.CallbackData?.StartsWith(CallbackPrefix, StringComparison.OrdinalIgnoreCase) == true;

    public async Task HandleAsync(TenantId tenantId, TelegramUpdate update, CancellationToken cancellationToken)
    {
        if (update.FromUserId is not { } userId || update.ChatId is not { } chatId)
            return;

        if (!Guid.TryParse(update.CallbackData?[CallbackPrefix.Length..], out var entryId))
            return;

        var binding = await _getBinding.HandleAsync(new GetTelegramIdentityBindingQuery(tenantId, userId), cancellationToken);
        var locale = binding?.LanguageCode;

        if (binding is null || binding.Status != TelegramBindingStatus.Active)
        {
            await _sender.SendAsync(tenantId, chatId, TelegramTemplateKeys.ErrorBindingRequired, locale, cancellationToken);
            return;
        }

        if (binding.ActorId is not { } actorId)
        {
            await _sender.SendAsync(tenantId, chatId, TelegramTemplateKeys.ErrorAccountNotLinked, locale, cancellationToken);
            return;
        }

        var result = await _bookingPort.AcceptPromotionAsync(tenantId, actorId, entryId, cancellationToken);

        // Only a named success says the seat is taken; anything else says the offer is not there (never the happy path by default, #2708).
        var templateKey = result.Outcome == TelegramBookingOutcome.PromotionAccepted
            ? TelegramTemplateKeys.WaitlistSeatTaken
            : TelegramTemplateKeys.WaitlistOfferGone;

        await _sender.SendAsync(tenantId, chatId, templateKey, locale, cancellationToken);
        await _updateLastSeen.HandleAsync(new UpdateLastSeenCommand(tenantId, userId), cancellationToken);
    }
}

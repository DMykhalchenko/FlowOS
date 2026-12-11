// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Handlers;

public sealed class TelegramCancelBookingHandler : ITelegramUpdateHandler
{
    private const string CallbackPrefix = "booking:cancel:";

    private readonly GetTelegramIdentityBindingHandler _getBinding;
    private readonly UpdateLastSeenHandler _updateLastSeen;
    private readonly INotificationSender _sender;
    private readonly ITelegramBookingPort _bookingPort;

    public TelegramCancelBookingHandler(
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

        if (!Guid.TryParse(update.CallbackData?[CallbackPrefix.Length..], out var bookingId))
            return;

        var binding = await _getBinding.HandleAsync(
            new GetTelegramIdentityBindingQuery(tenantId, userId), cancellationToken);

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

        var result = await _bookingPort.CancelBookingAsync(tenantId, actorId, bookingId, cancellationToken);

        var templateKey = result.Outcome switch
        {
            TelegramBookingOutcome.Cancelled => TelegramTemplateKeys.BookingCancelled,
            TelegramBookingOutcome.CancelledWithoutRefund => TelegramTemplateKeys.BookingCancelledWithoutRefund,
            TelegramBookingOutcome.CancelledMovedLate => TelegramTemplateKeys.BookingCancelledMovedLate,
            TelegramBookingOutcome.ClassStarted => TelegramTemplateKeys.BookingCancellationClosed,
            // Same lie, the other way round (#2708): an unnamed outcome said «cancelled» to someone whose
            // booking is still standing.
            _ => TelegramTemplateKeys.BookingFailed,
        };

        await _sender.SendAsync(tenantId, chatId, templateKey, locale, cancellationToken);
        await _updateLastSeen.HandleAsync(new UpdateLastSeenCommand(tenantId, userId), cancellationToken);
    }
}

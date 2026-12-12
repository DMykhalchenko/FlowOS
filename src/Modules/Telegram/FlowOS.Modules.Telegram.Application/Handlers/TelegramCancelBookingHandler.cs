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

    // The second step (DEC-338 item 1): «Точно?» is asked by the first callback, and the cancel itself is done only by the confirmed one.
    internal const string ConfirmPrefix = "booking:cancel_yes:";
    internal const string DeclinePrefix = "booking:cancel_no:";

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
        update.CallbackData is { } data
        && (data.StartsWith(CallbackPrefix, StringComparison.OrdinalIgnoreCase)
            || data.StartsWith(ConfirmPrefix, StringComparison.OrdinalIgnoreCase)
            || data.StartsWith(DeclinePrefix, StringComparison.OrdinalIgnoreCase));

    public async Task HandleAsync(TenantId tenantId, TelegramUpdate update, CancellationToken cancellationToken)
    {
        if (update.FromUserId is not { } userId || update.ChatId is not { } chatId)
            return;

        var data = update.CallbackData!;
        var confirmed = data.StartsWith(ConfirmPrefix, StringComparison.OrdinalIgnoreCase);
        var declined = data.StartsWith(DeclinePrefix, StringComparison.OrdinalIgnoreCase);
        var prefix = confirmed ? ConfirmPrefix : declined ? DeclinePrefix : CallbackPrefix;
        if (!Guid.TryParse(data[prefix.Length..], out var bookingId))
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

        if (declined)
        {
            await _sender.SendAsync(tenantId, chatId, TelegramTemplateKeys.BookingCancelKept, locale, cancellationToken);
            await _updateLastSeen.HandleAsync(new UpdateLastSeenCommand(tenantId, userId), cancellationToken);
            return;
        }

        if (!confirmed)
        {
            await _sender.SendAsync(
                tenantId, chatId, TelegramTemplateKeys.BookingCancelConfirm, locale, cancellationToken,
                buttons:
                [
                    TelegramButton.Callback(TelegramTemplateKeys.ButtonYesCancel, $"{ConfirmPrefix}{bookingId}"),
                    TelegramButton.Callback(TelegramTemplateKeys.ButtonNo, $"{DeclinePrefix}{bookingId}"),
                ]);
            await _updateLastSeen.HandleAsync(new UpdateLastSeenCommand(tenantId, userId), cancellationToken);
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

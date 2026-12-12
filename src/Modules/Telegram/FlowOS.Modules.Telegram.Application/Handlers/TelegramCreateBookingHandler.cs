// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Handlers;

public sealed class TelegramCreateBookingHandler : ITelegramUpdateHandler
{
    private const string CallbackPrefix = "booking:create:";

    private readonly GetTelegramIdentityBindingHandler _getBinding;
    private readonly UpdateLastSeenHandler _updateLastSeen;
    private readonly INotificationSender _sender;
    private readonly ITelegramBookingPort _bookingPort;

    public TelegramCreateBookingHandler(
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

        if (!Guid.TryParse(update.CallbackData?[CallbackPrefix.Length..], out var slotId))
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

        var result = await _bookingPort.RequestBookingAsync(tenantId, actorId, slotId, cancellationToken);

        var templateKey = result.Outcome switch
        {
            // #6336 — the checkout link is part of the booking reply itself, not a step the person must find.
            TelegramBookingOutcome.Confirmed when result.Payment is { Required: true } => TelegramTemplateKeys.BookingPaymentRequired,
            TelegramBookingOutcome.Confirmed when result.Payment is not null => TelegramTemplateKeys.BookingPaymentOffered,
            TelegramBookingOutcome.Confirmed => TelegramTemplateKeys.BookingConfirmed,
            TelegramBookingOutcome.ClassFull => TelegramTemplateKeys.BookingClassFull,
            TelegramBookingOutcome.AlreadyBooked => TelegramTemplateKeys.BookingAlreadyBooked,
            // #2708 — this arm used to be `BookingConfirmed`. So NotFound (a slot that does not exist) and
            // Refused (the domain saying no) both told the person their booking WORKED. A default must
            // never be the happy path: an outcome we cannot name is not a success we can promise.
            _ => TelegramTemplateKeys.BookingFailed,
        };

        var parameters = result.Payment is { } payment
            ? new Dictionary<string, string> { ["PayUrl"] = payment.CheckoutUrl }
            : null;

        // DEC-338: a confirmed booking offers its own cancel (the second step asks «Точно?»). The payment replies carry the pay link and stay without it.
        IReadOnlyList<TelegramButton>? buttons = templateKey == TelegramTemplateKeys.BookingConfirmed && result.BookingId is { } bookingId
            ? [TelegramButton.Callback(TelegramTemplateKeys.ButtonCancelBooking, $"booking:cancel:{bookingId}")]
            : null;

        await _sender.SendAsync(tenantId, chatId, templateKey, locale, cancellationToken, parameters, buttons);
        await _updateLastSeen.HandleAsync(new UpdateLastSeenCommand(tenantId, userId), cancellationToken);
    }
}

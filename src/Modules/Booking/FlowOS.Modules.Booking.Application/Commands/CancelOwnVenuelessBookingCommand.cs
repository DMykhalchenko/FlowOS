// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #7475 — a participant cancels their own booking on a class with no studio. Nothing is keyed by a tenant:
// the booking is found through its slot, and the window is the slot owner's, reported by the caller.
public sealed record CancelOwnVenuelessBookingCommand(
    BookingId BookingId,
    SlotId SlotId,
    DateTimeOffset ClassStartUtc,
    TimeSpan CancellationWindow,
    string ReasonCode,
    bool AllowAfterWindowWithoutRefund = false);

public sealed class CancelOwnVenuelessBookingHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public CancelOwnVenuelessBookingHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    // Returns whether the payment is kept (cancelled after the window). No DTO: a platform-actor subject has no
    // ClientId, which BookingDto.From reads (see CancelVenuelessBookingHandler).
    public async Task<bool> HandleAsync(CancelOwnVenuelessBookingCommand command, CancellationToken cancellationToken)
    {
        var booking = (await _repository.GetBySlotIdsAsync([command.SlotId], cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(b => b.Id == command.BookingId)
            ?? throw new InvalidOperationException("booking.not_found");

        booking.CancelAsVenuelessParticipant(
            _clock.GetUtcNow(), command.ClassStartUtc, command.CancellationWindow, command.ReasonCode, command.AllowAfterWindowWithoutRefund);

        var withoutRefund = booking.CancelledWithoutRefund;
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return withoutRefund;
    }
}

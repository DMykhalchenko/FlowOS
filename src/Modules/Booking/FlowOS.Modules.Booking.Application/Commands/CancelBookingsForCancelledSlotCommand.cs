// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #6591 — a cancelled class takes its bookings with it. Keyed by the slot alone, like the «Бронювання» read
// (GetBySlotIdsAsync): a SlotId is globally unique, and a venue-less class has no tenant to key on. The
// caller is the Scheduling event's consumer, so the slot id is already the trusted scope.
public sealed record CancelBookingsForCancelledSlotCommand(SlotId SlotId);

public sealed class CancelBookingsForCancelledSlotHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public CancelBookingsForCancelledSlotHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<int> HandleAsync(
        CancelBookingsForCancelledSlotCommand command,
        CancellationToken cancellationToken)
    {
        var bookings = await _repository.GetBySlotIdsAsync([command.SlotId], cancellationToken).ConfigureAwait(false);
        var active = bookings.Where(b => b.Status != BookingStatus.Cancelled).ToList();
        if (active.Count == 0)
        {
            return 0;
        }

        var now = _clock.GetUtcNow();
        foreach (var booking in active)
        {
            booking.CancelBecauseClassCancelled(now);
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return active.Count;
    }
}

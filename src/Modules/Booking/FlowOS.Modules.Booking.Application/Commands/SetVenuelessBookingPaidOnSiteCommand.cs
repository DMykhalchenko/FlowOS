// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #11577 layer 3 (D52-X43a) — the teacher of a class with NO studio marks («оплачено») or takes back the mark of a person's seat she was paid for on the spot. The booking is found through its slot (nothing here is keyed by a
// tenant), and that the caller owns the slot is Scheduling's fact, which Booking must not read: the caller decides it, as for every other venue-less command. A fact on the booking — no order, no payment, nothing charged.
public sealed record SetVenuelessBookingPaidOnSiteCommand(BookingId BookingId, SlotId SlotId, bool Paid);

public sealed class SetVenuelessBookingPaidOnSiteHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public SetVenuelessBookingPaidOnSiteHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(SetVenuelessBookingPaidOnSiteCommand command, CancellationToken cancellationToken)
    {
        var booking = (await _repository.GetBySlotIdsAsync([command.SlotId], cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(b => b.Id == command.BookingId)
            ?? throw new InvalidOperationException("booking.not_found");

        if (command.Paid)
            booking.MarkPaidOnSite(_clock.GetUtcNow());
        else
            booking.ClearPaidOnSite();

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

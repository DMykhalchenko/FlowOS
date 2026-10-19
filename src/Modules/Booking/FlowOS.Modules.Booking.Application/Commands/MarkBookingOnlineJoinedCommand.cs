// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #7368 (DEC-232 item 3) — the participant went into the online class through FlowOS. The window check
// (−30 min … +2 h) and the host/participant distinction were already made in Web (OnlineJoinDecision) before
// this is invoked; this only records the join on the aggregate so OnlineJoined is published. Keyed by its
// slot like CancelVenuelessBooking, so it works for a studio booking and a venue-less one alike with no
// tenant scope — the slot id is the scope, and a booking not on this slot is "not found", never a way to
// reach another class's booking by guessing an id.
public sealed record MarkBookingOnlineJoinedCommand(
    BookingId BookingId,
    SlotId SlotId,
    DateTimeOffset NowUtc);

public sealed class MarkBookingOnlineJoinedHandler
{
    private readonly IBookingRepository _repository;

    public MarkBookingOnlineJoinedHandler(IBookingRepository repository)
        => _repository = repository;

    public async Task HandleAsync(MarkBookingOnlineJoinedCommand command, CancellationToken cancellationToken)
    {
        var booking = (await _repository.GetBySlotIdsAsync([command.SlotId], cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(b => b.Id == command.BookingId)
            ?? throw new InvalidOperationException("booking.not_found");

        // Idempotent in the aggregate: a second tap and an at-least-once redelivery both fall through without
        // raising OnlineJoined again. The confirmed-status guard is the aggregate's, defensive of this path. Save
        // only when the aggregate actually changed, so a repeat is not a wasted DB round-trip.
        if (booking.MarkOnlineJoined(command.NowUtc))
        {
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}

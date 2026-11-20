// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

public sealed record MoveBookingsOnClientsMergedCommand(TenantId TenantId, ClientId SurvivorClientId, ClientId RetiredClientId);

// Moved = rows now on the survivor; Kept = active bookings left on the tombstone because the survivor already holds the slot. The caller logs them.
public sealed record MoveBookingsOnClientsMergedResult(int Moved, IReadOnlyList<BookingId> Kept);

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients: every booking of the retired client
// moves onto the survivor, history included. Re-runnable like the account-merge steps (#6092): it reads the retired
// client's rows fresh, so a redelivery finds nothing left to move.
//
// A retired booking that is still active for a slot the survivor already holds an active booking for is NOT moved — the
// survivor's wins (the plan's default on #7486) and ux_bookings_active_client_slot would refuse the move anyway. It
// stays on the tombstone and is returned in Kept; it is one row, not a reason to refuse the whole merge (DEC-137 §6).
public sealed class MoveBookingsOnClientsMergedHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public MoveBookingsOnClientsMergedHandler(IBookingRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task<MoveBookingsOnClientsMergedResult> HandleAsync(MoveBookingsOnClientsMergedCommand command, CancellationToken cancellationToken)
    {
        var bookings = await _repository.FindAllByClientAsync(command.TenantId, command.RetiredClientId, cancellationToken).ConfigureAwait(false);
        if (bookings.Count == 0)
            return new MoveBookingsOnClientsMergedResult(0, []);

        var now = _clock.GetUtcNow();
        var moved = 0;
        var kept = new List<BookingId>();
        foreach (var booking in bookings)
        {
            if (booking.Status != Domain.Entities.BookingStatus.Cancelled
                && await _repository.HasActiveBookingForSlotByClientAsync(command.TenantId, command.SurvivorClientId, booking.SlotId, cancellationToken).ConfigureAwait(false))
            {
                kept.Add(booking.Id);
                continue;
            }

            booking.MoveSubjectToClient(command.SurvivorClientId, now);
            moved++;
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new MoveBookingsOnClientsMergedResult(moved, kept);
    }
}

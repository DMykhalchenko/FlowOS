// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #7370 / DEC-233 item 4 — the person changes how they attend a hybrid class, until it starts. The class's facts (its format,
// hall capacity, start) are Scheduling's and reported by the caller, as for every booking command; whether the caller IS the
// booking's person is the caller's check, as for cancelling one's own booking.
//
// TenantId is null for a booking with no tenant (a venue-less class, DEC-107): it is then found through its slot, like the
// venue-less cancel. A tenant booking is found only inside its own tenant, so a booking id of another studio reads as absent.
public sealed record ChangeAttendanceModeCommand(
    TenantId? TenantId,
    BookingId BookingId,
    SlotId SlotId,
    AttendanceMode NewMode,
    ClassFormat SlotFormat,
    int SlotCapacity,
    DateTimeOffset SlotStartUtc);

public sealed class ChangeAttendanceModeHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public ChangeAttendanceModeHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(ChangeAttendanceModeCommand command, CancellationToken cancellationToken)
    {
        // The count and the change it justifies must not be separable by another booker (#6178): two people moving into the last hall seat.
        await _repository.ExecuteUnderSlotCapacityLockAsync(command.SlotId, async ct =>
        {
            var booking = (command.TenantId is { } tenantId
                    ? await _repository.FindAsync(command.BookingId, tenantId, ct).ConfigureAwait(false)
                    : (await _repository.GetBySlotIdsAsync([command.SlotId], ct).ConfigureAwait(false)).FirstOrDefault(b => b.Id == command.BookingId))
                ?? throw new InvalidOperationException("booking.not_found");

            // The booking is not in the count while it is Online, so the seats left are the capacity minus the hall's bookings as they stand.
            // A seat held by an open invitation is as taken as a confirmed one (DEC-394), as in every other hall count.
            var inPerson = command.SlotFormat == ClassFormat.Hybrid
                ? await InvitationSeats.HeldAsync(_repository, command.SlotId, _clock.GetUtcNow(), ct, hallOnly: true).ConfigureAwait(false)
                : 0;

            booking.ChangeAttendanceMode(command.NewMode, command.SlotFormat, command.SlotCapacity - inPerson, command.SlotStartUtc, _clock.GetUtcNow());

            await _repository.SaveChangesAsync(ct).ConfigureAwait(false);
            return 0;
        }, cancellationToken).ConfigureAwait(false);
    }
}

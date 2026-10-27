// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Modules.Booking.Application.Commands;

// #5159 — the venue-less counterpart to CreateBookingCommand. Deliberately its own command rather than
// a branch of CreateBookingCommand: every tenant concept on that record (TenantSuspended,
// TenantBookingClosed, trial eligibility, membership, email/phone confirmation) has no venue-less
// equivalent in this feature's scope (Booking.CreateForVenuelessEvent's own comment) — a branch would
// need every existing tenant-scoped caller to pass dummy values for fields that mean nothing to them.
public sealed record CreateVenuelessBookingCommand(
    PlatformActorId ParticipantActorId,
    SlotId SlotId,
    int SlotCapacity,
    // #3006 — resolved by the caller, same reasoning as CreateBookingCommand's own field: Booking cannot
    // reference Scheduling, so the identity comparison happens where both are known.
    bool BookerIsSlotInstructor,
    DateTimeOffset SlotStartUtc,
    bool SlotStatusIsBookingOpen,
    AttributionInfo? Attribution = null);

public sealed class CreateVenuelessBookingHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public CreateVenuelessBookingHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<VenuelessBookingDto> HandleAsync(CreateVenuelessBookingCommand command, CancellationToken cancellationToken)
    {
        // #6178 — same lock as CreateBookingHandler: the count and the save it justifies are one step.
        return await _repository.ExecuteUnderSlotCapacityLockAsync(command.SlotId, async ct =>
        {
            var duplicateActive = await _repository.HasActiveBookingForSlotByActorAsync(
                command.ParticipantActorId, command.SlotId, ct).ConfigureAwait(false);

            var confirmedCounts = await _repository.CountConfirmedForSlotsAsync(
                [command.SlotId], ct).ConfigureAwait(false);
            var confirmedCount = confirmedCounts.TryGetValue(command.SlotId, out var count) ? count : 0;

            var now = _clock.GetUtcNow();
            var booking = BookingAggregate.CreateForVenuelessEvent(
                command.ParticipantActorId, command.SlotId, command.BookerIsSlotInstructor,
                command.SlotStatusIsBookingOpen, command.SlotStartUtc, now, command.Attribution);
            booking.Confirm(command.SlotCapacity - confirmedCount, duplicateActive, now);

            await _repository.AddAsync(booking, ct).ConfigureAwait(false);
            await _repository.SaveChangesAsync(ct).ConfigureAwait(false);

            return VenuelessBookingDto.From(booking);
        }, cancellationToken).ConfigureAwait(false);
    }
}

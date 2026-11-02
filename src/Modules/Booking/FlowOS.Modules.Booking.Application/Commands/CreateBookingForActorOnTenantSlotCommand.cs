// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Modules.Booking.Application.Commands;

// #7480 / DEC-276 items 2–4 — the booking of a practitioner's class in a studio's hall: the subject is the student's own
// actor, the tenant is the tenant of the PLACE, and no studio Client is created. Its own command, like the venue-less one,
// because the tenant concepts of CreateBookingCommand (suspension, the booking-acceptance gate, trial, membership, e-mail and
// phone confirmation) belong to the studio's own product and the studio does not sell this class — a membership stays
// Client-scoped (design note §9 Q3). The caller states the owner kind and the aggregate refuses anything but a practitioner's slot.
public sealed record CreateBookingForActorOnTenantSlotCommand(
    PlatformActorId ParticipantActorId,
    TenantId TenantOfPlace,
    SlotId SlotId,
    int SlotCapacity,
    bool SlotOwnerIsPractitioner,
    bool BookerIsSlotInstructor,
    DateTimeOffset SlotStartUtc,
    bool SlotStatusIsBookingOpen,
    AttributionInfo? Attribution = null);

public sealed class CreateBookingForActorOnTenantSlotHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;

    public CreateBookingForActorOnTenantSlotHandler(IBookingRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<VenuelessBookingDto> HandleAsync(CreateBookingForActorOnTenantSlotCommand command, CancellationToken cancellationToken)
    {
        // #6178 — the count and the save it justifies are one step, as in the other two create handlers.
        return await _repository.ExecuteUnderSlotCapacityLockAsync(command.SlotId, async ct =>
        {
            var duplicateActive = await _repository.HasActiveBookingForSlotByActorAsync(
                command.ParticipantActorId, command.SlotId, ct).ConfigureAwait(false);

            // DEC-394 — a seat held by a teacher's open invitation is as taken as a confirmed one.
            var confirmedCount = await InvitationSeats.HeldAsync(_repository, command.SlotId, _clock.GetUtcNow(), ct).ConfigureAwait(false);

            var now = _clock.GetUtcNow();
            var booking = BookingAggregate.CreateForActorOnTenantSlot(
                command.ParticipantActorId, command.TenantOfPlace, command.SlotId, command.SlotOwnerIsPractitioner,
                command.BookerIsSlotInstructor, command.SlotStatusIsBookingOpen, command.SlotStartUtc,
                now, command.Attribution);
            booking.Confirm(command.SlotCapacity - confirmedCount, duplicateActive, now);

            await _repository.AddAsync(booking, ct).ConfigureAwait(false);
            await _repository.SaveChangesAsync(ct).ConfigureAwait(false);

            return VenuelessBookingDto.From(booking);
        }, cancellationToken).ConfigureAwait(false);
    }
}

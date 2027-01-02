// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Hiding;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Application.Seats;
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
    AttributionInfo? Attribution = null,
    // #7370 / DEC-233 — see CreateBookingCommand.SlotFormat.
    ClassFormat SlotFormat = ClassFormat.InPerson,
    AttendanceMode? AttendanceMode = null,
    // DEC-281 / #7558 — the platform terms and policy the person agreed to by this booking, where the sheet asked; null where none is recorded.
    ConsentRecord? Consent = null,
    // #12666 — the student's valid abonement from this class's teacher, resolved by the caller (Booking cannot see Memberships); null = pay-per-class.
    Guid? TeacherMembershipId = null,
    // #12748 — the visitor's last non-direct touch, stored beside the first one.
    AttributionInfo? LastTouch = null,
    // #7789 — the student's note for the leader of the class (Booking.SetStudentNote).
    string? StudentNote = null)
{
    // #12829 — every door says who is booking; there is no default.
    public required BookingAuthor Author { get; init; }
}

public sealed class CreateBookingForActorOnTenantSlotHandler
{
    private readonly IBookingRepository _repository;
    private readonly TimeProvider _clock;
    private readonly ISlotHidingGate? _hidingGate;
    private readonly ISlotSeatRule? _seatRule;

    public CreateBookingForActorOnTenantSlotHandler(IBookingRepository repository, TimeProvider? clock = null, ISlotHidingGate? hidingGate = null, ISlotSeatRule? seatRule = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
        _hidingGate = hidingGate;
        _seatRule = seatRule;
    }

    public async Task<VenuelessBookingDto> HandleAsync(CreateBookingForActorOnTenantSlotCommand command, CancellationToken cancellationToken)
    {
        // #10012, DEC-139 — a class of a person hidden everywhere is not there to be booked; the lists leave it out and so does the write.
        if (_hidingGate is not null && await _hidingGate.IsHiddenAsync(command.SlotId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Booking.SlotNotFound);

        var seatFormat = await _seatRule.SeatFormatAsync(command.SlotId, command.SlotFormat, cancellationToken).ConfigureAwait(false);

        // #6178 — the count and the save it justifies are one step, as in the other two create handlers.
        return await _repository.ExecuteUnderSlotCapacityLockAsync(command.SlotId, async ct =>
        {
            var duplicateActive = await _repository.HasActiveBookingForSlotByActorAsync(
                command.ParticipantActorId, command.SlotId, ct).ConfigureAwait(false);

            // DEC-394 — a seat held by a teacher's open invitation is as taken as a confirmed one.
            var confirmedCount = await InvitationSeats.HeldAsync(_repository, command.SlotId, _clock.GetUtcNow(), ct, seatFormat == ClassFormat.Hybrid).ConfigureAwait(false);

            var now = _clock.GetUtcNow();
            var booking = BookingAggregate.CreateForActorOnTenantSlot(
                command.ParticipantActorId, command.TenantOfPlace, command.SlotId, command.SlotOwnerIsPractitioner,
                command.BookerIsSlotInstructor, command.SlotStatusIsBookingOpen, command.SlotStartUtc,
                now, command.Attribution, command.SlotFormat, command.AttendanceMode, command.TeacherMembershipId, author: command.Author);
            if (command.Consent is { } consent)
                booking.RecordConsent(consent);
            booking.RecordLastTouch(command.LastTouch);
            // #7789 — the note typed on the booking form is written with the booking itself: one save, so a too-long one takes no seat.
            if (command.StudentNote is { } note)
                booking.SetStudentNote(note, now);
            booking.Confirm(command.SlotCapacity - confirmedCount, duplicateActive, now, seatFormat);

            await _repository.AddAsync(booking, ct).ConfigureAwait(false);
            await _repository.SaveChangesAsync(ct).ConfigureAwait(false);

            return VenuelessBookingDto.From(booking);
        }, cancellationToken).ConfigureAwait(false);
    }
}

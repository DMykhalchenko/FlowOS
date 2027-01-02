// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Hiding;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Application.Seats;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Modules.Booking.Application.Commands;

public sealed record CreateBookingCommand(
    TenantId TenantId,
    ClientId ClientId,
    SlotId SlotId,
    int SlotCapacity,
    bool TenantSuspended,
    // #3006 — resolved by the caller (actor → StudioInstructor.LinkedActorId): Booking cannot reference
    // Scheduling, so the identity comparison happens where both are known and the rule stays in the domain.
    bool BookerIsSlotInstructor,
    // #3067 — REQUIRED and positional, like BookerIsSlotInstructor above and for the same reason: Booking
    // cannot reference Scheduling, so the caller reports the slot's start and the domain decides whether the
    // class has begun. A default here would let every existing caller compile unchanged and silently opt
    // out — which is exactly how ScheduleSlot.IsBookableAt ended up guarding 3 of 7 entry points.
    DateTimeOffset SlotStartUtc,
    // #4343 — REQUIRED, no default, same reasoning as SlotStartUtc above: this is the STATUS half of
    // `ScheduleSlot.IsBookableAt` (Status == BookingOpen). The time half above was closed by #3067; the
    // status half stayed a predicate every caller had to remember to ask, and the in-app EventDetail path
    // asked nothing — a booking was created AND confirmed on a Cancelled or Draft slot. A default would
    // repeat exactly that hole for the next caller that forgets.
    bool SlotStatusIsBookingOpen,
    Guid? MembershipId = null,
    AttributionInfo? Attribution = null,
    // Trial-class facts, reported by the Web caller and decided by the domain (#3257, Feature A #3238):
    // Booking cannot reach Payments or the booking history, so the caller resolves the provider-enabled +
    // priced-class preconditions and the per-discipline newcomer check, then reports the two raw facts.
    // Trailing and defaulted so the non-trial callers stay unchanged; Booking.Create re-guards them.
    bool TrialRequested = false,
    bool HasPriorConfirmedBookingInDiscipline = false,
    // #11190 — the event-type half of «may this be a trial»: Booking cannot reference Scheduling, so the caller reports whether the slot is an ordinary group class (ScheduleEventType.Class). Trailing like the facts above but
    // defaulted FALSE, the safe side: a caller that asks for a trial and does not say the slot is a class is refused by the domain (trial.not_eligible_for_event_type), never given one by silence.
    bool SlotIsRegularClass = false,
    // #3745 — the tenant's booking-acceptance gate (Tenant.IsBookingOpen), resolved by the caller: Booking
    // cannot reference Platform. Trailing and defaulted like the trial facts above, for the same reason —
    // only a caller that actually resolves the gate (the public storefront's HTTP API, the Telegram bot)
    // passes true; every other caller books exactly as it did before this field existed.
    bool TenantBookingClosed = false,
    // #3643 (Feature B) — which billing mode the caller resolved this trial claim under. Trailing/defaulted
    // like its siblings above so a caller that omits it books a Free-mode trial (today's only behaviour).
    bool TrialIsDiscounted = false,
    // #7370 / DEC-233 — the class's format and how the person attends, trailing and defaulted: a caller that omits them books
    // an in-person class exactly as before. The format is Scheduling's fact, so the caller reports it; a hybrid class
    // requires AttendanceMode (the domain refuses without), an in-person-only or online-only one fixes it.
    ClassFormat SlotFormat = ClassFormat.InPerson,
    AttendanceMode? AttendanceMode = null,
    // DEC-281 — the platform terms and policy in force at a door that records consent by the act (the public page, the widget); null where none is recorded.
    ConsentRecord? Consent = null,
    // #7673 (R1) — the slot's confidentiality switch, reported by the caller (Booking cannot reference Scheduling). A confidential class is booked by the person's own route and mints no CRM client of the space, so this
    // command, which is the Client route, refuses it. Trailing and defaulted like its siblings: the guard is the last line, the route choice at each door is the first (ActorSlotBooker).
    bool SlotIsConfidential = false,
    // #7635 (DEC-341) — the door the person booked through, stated by the caller that IS that door (the public page, the widget, the app); null for staff, reschedules and seeds.
    BookedThrough? BookedThrough = null,
    // #11965 — the booking this one replaces in a move (RescheduleClient only); the first-touch counts skip it.
    Guid? RescheduledFromBookingId = null,
    // D52-X70 (#12332) — the person's own move made after the deadline (RescheduleClient only).
    bool MovedAfterCancellationDeadline = false,
    // #12748 — the visitor's last non-direct touch, stored beside the first one.
    AttributionInfo? LastTouch = null,
    // #7789 — the student's note for the leader of the class (Booking.SetStudentNote).
    string? StudentNote = null)
{
    // #12829 — every door says who is booking; there is no default.
    public required BookingAuthor Author { get; init; }
}

public sealed class CreateBookingHandler
{
    private readonly IBookingRepository _repository;
    private readonly IMembershipValidationPort? _membershipValidation;
    private readonly TimeProvider _clock;
    private readonly ISlotHidingGate? _hidingGate;
    private readonly ISlotSeatRule? _seatRule;

    // The clock defaults, unlike SlotStartUtc: a missing clock cannot disable the guard, it only falls back
    // to real time, so the "silent opt-out" argument that makes SlotStartUtc required does not apply here.
    public CreateBookingHandler(
        IBookingRepository repository,
        IMembershipValidationPort? membershipValidation = null,
        TimeProvider? clock = null,
        ISlotHidingGate? hidingGate = null,
        ISlotSeatRule? seatRule = null)
    {
        _repository = repository;
        _membershipValidation = membershipValidation;
        _clock = clock ?? TimeProvider.System;
        _hidingGate = hidingGate;
        _seatRule = seatRule;
    }

    public async Task<BookingDto> HandleAsync(CreateBookingCommand command, CancellationToken cancellationToken)
    {
        if (command.SlotIsConfidential)
            throw new InvalidOperationException(DomainErrorCodes.Booking.ConfidentialClassHasNoClient);

        // #10012, DEC-139 — a class of a person hidden everywhere is not there to be booked; the lists leave it out and so does the write.
        if (_hidingGate is not null && await _hidingGate.IsHiddenAsync(command.SlotId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Booking.SlotNotFound);

        if (_membershipValidation is not null)
        {
            await _membershipValidation.ValidateForBookingAsync(command.TenantId, command.MembershipId, command.SlotId.Value, cancellationToken)
                .ConfigureAwait(false);
        }

        var seatFormat = await _seatRule.SeatFormatAsync(command.SlotId, command.SlotFormat, cancellationToken).ConfigureAwait(false);

        // #6178 — the count and the save it justifies must not be separable by another booker.
        return await _repository.ExecuteUnderSlotCapacityLockAsync(command.SlotId, async ct =>
        {
            var duplicateActive = await _repository.HasActiveBookingForSlotAsync(
                command.TenantId, command.ClientId, command.SlotId, ct).ConfigureAwait(false);

            // #7370 — a hybrid class's hall seats are counted over in-person bookings only; the online part has no limit (#14124: unless the class is one seat).
            var confirmedCount = seatFormat == ClassFormat.Hybrid
                ? (await _repository.CountConfirmedInPersonForSlotsAsync([command.SlotId], ct).ConfigureAwait(false)).GetValueOrDefault(command.SlotId)
                : await _repository.CountConfirmedForSlotAsync(command.TenantId, command.SlotId, ct).ConfigureAwait(false);

            // #3106 — the membership travels the last step. It was validated above and then dropped; the
            // booking now REMEMBERS which one admitted this person, so consumption (#3104) spends from the
            // same one rather than resolving a second time against a later state of the data.
            var now = _clock.GetUtcNow();
            var booking = BookingAggregate.Create(command.TenantId, command.ClientId, command.SlotId, command.TenantSuspended, command.BookerIsSlotInstructor, command.SlotStatusIsBookingOpen, command.SlotStartUtc, now, command.Attribution, command.MembershipId, command.TrialRequested, command.HasPriorConfirmedBookingInDiscipline, command.TenantBookingClosed, command.TrialIsDiscounted, command.SlotFormat, command.AttendanceMode, command.SlotIsRegularClass, command.BookedThrough, command.RescheduledFromBookingId, command.MovedAfterCancellationDeadline, author: command.Author);
            if (command.Consent is { } consent)
                booking.RecordConsent(consent);
            booking.RecordLastTouch(command.LastTouch);
            // #7789 — the note typed on the booking form is written with the booking itself: one save, so a too-long one takes no seat.
            if (command.StudentNote is { } note)
                booking.SetStudentNote(note, now);
            booking.Confirm(command.SlotCapacity - confirmedCount, duplicateActive, now, seatFormat);

            await _repository.AddAsync(booking, ct).ConfigureAwait(false);
            await _repository.SaveChangesAsync(ct).ConfigureAwait(false);

            return BookingDto.From(booking);
        }, cancellationToken).ConfigureAwait(false);
    }
}

// SPDX-License-Identifier: Apache-2.0
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Booking;

// The outcome of a reschedule (#2847). Reschedule is not a domain command — it is an orchestrated
// cancel-then-rebook, and its honesty lives in these branches: each is a real end-state the UI must
// distinguish, because "it moved" and "the new slot was full so nothing moved" look identical to a
// screenshot but are opposite to the student holding the booking.
public enum RescheduleOutcome
{
    // New booking created AND the original released. The move happened.
    Rescheduled,
    // The new slot is full: NO new booking was made and the original is untouched. The UI offers the
    // new slot's waitlist — the original is kept until a real new booking exists (AC: full → waitlist,
    // never lose the spot).
    NewSlotFull,
    // The new booking failed for a non-capacity reason: the original is intact. The UI surfaces recovery.
    NewBookingFailed,
    // The new booking was created but the original could not be released (e.g. the original class has
    // already begun). The student now holds BOTH — told to cancel the original manually. Never silent.
    OriginalNotReleased,
    // A referenced slot no longer exists.
    NotFound,
    // #6223 — the target slot already carries an active booking for this same client (INV-BKG-003,
    // booking.duplicate_active_booking). Distinct from NewBookingFailed because a host-initiated
    // transfer must surface this BY NAME (#6223 AC) rather than as a generic failure; self-service
    // reschedule's own UI still folds it into the same generic message as any other NewBookingFailed
    // case, so splitting it out here changes nothing there.
    AlreadyBooked,
    // D52-X69 (#12188) — the person's answer came after the deadline of the proposal (2 h before the original class): nothing moved.
    ProposalExpired,
}

public interface IRescheduleClient
{
    // The tenant's bookable future slots to move to — the original excluded, only slots with room
    // (a full slot cannot be a reschedule target; the orchestration's NewSlotFull covers a fill-in-between
    // race). Pre-seeds the reschedule step so the student picks from the same studio's real availability.
    Task<IReadOnlyList<AvailableSlotDto>> GetCandidateSlotsAsync(
        Guid tenantId, Guid excludeSlotId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    // Move the actor's confirmed booking from originalSlotId to newSlotId. new-booking-FIRST: the new
    // booking is created before the original is cancelled, so a failed rebook never loses the spot.
    Task<RescheduleOutcome> RescheduleAsync(
        Guid originalSlotId,
        Guid originalBookingId,
        Guid newSlotId,
        PlatformActorId actor,
        CancellationToken cancellationToken);

    // #6223 — the HOST-facing move: a host transfers a PARTICIPANT's booking, not their own. Unlike
    // RescheduleAsync, the destination CRM client is not derived from any acting actor at all — it is
    // the original booking's own ClientId, passed straight through. Reusing RescheduleAsync unchanged
    // would silently attach the new booking to the HOST's own CRM record instead of the participant's
    // (see the issue's "Resolved design direction"). Works for linked and phone-only/unlinked
    // participants alike, because an existing ClientId needs no PlatformActorId to resolve.
    Task<RescheduleOutcome> TransferAsync(
        Guid originalSlotId,
        Guid originalBookingId,
        Guid newSlotId,
        Guid clientId,
        CancellationToken cancellationToken);

    // #6223 — per-participant BEST-EFFORT (owner ruling): whoever fits moves; a participant whose target
    // has since filled keeps their original booking and is surfaced individually. No batch rollback — the
    // existing single-transfer RescheduleOutcome is simply applied once per participant, in a loop, here.
    Task<IReadOnlyDictionary<Guid, RescheduleOutcome>> TransferParticipantsAsync(
        Guid originalSlotId,
        Guid newSlotId,
        IReadOnlyList<(Guid BookingId, Guid ClientId)> participants,
        CancellationToken cancellationToken);

    // D52-X69 (#12188) — the person's «Погодитись» to a space's proposal to move them: the held seat is confirmed, the order moves onto it, and the original booking
    // is released. A default that throws, like the repository's: only the real client answers a proposal.
    Task<RescheduleOutcome> AcceptTransferProposalAsync(PlatformActorId answerActor, Guid proposalId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    // «Залишити як є» (the person) and «Скасувати пропозицію» (the host who proposed): the held seat is freed and the booking stays as it was. Rescheduled means the proposal
    // was ended; NotFound is a proposal of someone else's or none; ProposalExpired is one that was already answered or has lapsed (a second press, a stale tab).
    Task<RescheduleOutcome> DeclineTransferProposalAsync(PlatformActorId answerActor, Guid proposalId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    Task<RescheduleOutcome> WithdrawTransferProposalAsync(PlatformActorId hostActor, Guid proposalId, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    // D52-X69 (#12188; board EventMoveStudent) — «Запропонувати»: the space offers a booked person with an account a seat in another class and holds it until they answer.
    // Rescheduled = proposed; NewSlotFull, AlreadyBooked (already on the new class or already proposed), ProposalExpired (less than two hours to the original class) and NotFound say why not.
    // The money and the original booking are not touched here: they follow the person's «Погодитись».
    Task<RescheduleOutcome> ProposeTransferAsync(PlatformActorId hostActor, PlatformActorId answerActor, Guid originalBookingId, Guid newSlotId, CancellationToken cancellationToken, string? message = null) =>
        throw new NotSupportedException();
}

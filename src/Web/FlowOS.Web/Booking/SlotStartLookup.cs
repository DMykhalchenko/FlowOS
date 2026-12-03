// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// #4343 — the two facts CreateBookingCommand's slot-level guards need (SlotStartUtc, SlotStatusIsBookingOpen),
// resolved together in one round trip via the full aggregate rather than the FeedSlotDto projection
// FindStartUtcAsync below uses (that DTO is shared by five read-only feed projections and does not carry
// Status — widening it for one booking-path fact was a larger blast radius than this needs).
// #11767, #11776 — OwnedByPractitioner and Confidential ride along: on a teacher's class the actor route holds, the studio books no client (DEC-276).
// #6767 — IsIndividual rides along: the waitlist boundary refuses an individual slot, and Booking cannot ask
// Scheduling, so the host resolves it here from the aggregate rather than trusting a request body.
// #12059 — Discipline, PriceKopecks and EventType ride along: a host door asks TrialEligibilityLookup about the slot like every other door.
public readonly record struct SlotBookingFacts(DateTimeOffset StartUtc, bool IsBookingOpen, bool IsIndividual = false, FlowOS.BuildingBlocks.Domain.Online.ClassFormat Format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, bool OwnedByPractitioner = false, bool Confidential = false,
    string? Discipline = null, long? PriceKopecks = null, string? EventType = null)
{
    // The studio's own doors ask this of a slot read under its tenant, which is therefore a class held in its space.
    public bool IsClosedToTheStudio(IReleaseFlagGate flags) => ActorSlotBooker.IsActorRouteOfHallClass(OwnedByPractitioner, Confidential, flags);
}

// #3067 — resolves a slot's start instant for the booking paths that hold only a SlotId.
//
// The student-facing paths already carry the slot's detail (EventDetailDto.StartUtc) and pass it straight
// through. The staff/API paths do not: they receive a SlotId and a capacity from a request, and nothing
// else — the same asymmetry SlotInstructorBookerCheck exists to bridge, for the same reason (Booking must
// not reference Scheduling, so the composition happens here in the host, #1904).
//
// <para><b>It is resolved here and deliberately NOT taken from the request.</b> The neighbouring cancel
// endpoint accepts <c>ClassStartUtc</c> in its body and feeds it to the cancellation-window guard, which
// means a caller can choose the value the guard is measured against. Repeating that shape here would make
// the past-class guard decorative: anyone could book a class that already happened by claiming it starts
// tomorrow. A guard is only worth the trust placed in its input.</para>
public sealed class SlotStartLookup
{
    private readonly GetSlotsByIdsQueryHandler _slots;
    private readonly IScheduleSlotRepository _repository;

    public SlotStartLookup(GetSlotsByIdsQueryHandler slots, IScheduleSlotRepository repository)
    {
        _slots = slots;
        _repository = repository;
    }

    /// <summary>
    /// The slot's start instant, or <c>null</c> when this tenant has no such slot.
    ///
    /// <para>Null is FAIL-CLOSED by contract: a caller that cannot establish when the class starts has not
    /// shown that it lies in the future, and must refuse rather than proceed. The query is tenant-scoped, so
    /// a slot belonging to another tenant also answers null — which is the correct answer to "may this
    /// tenant book it", arrived at from a different direction.</para>
    /// </summary>
    public async Task<DateTimeOffset?> FindStartUtcAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        var slots = await _slots
            .HandleAsync(new GetSlotsByIdsQuery(tenantId, [slotId]), cancellationToken)
            .ConfigureAwait(false);

        return slots.Count == 0 ? null : slots[0].StartUtc;
    }

    // #4343 — for a caller that also needs SlotStatusIsBookingOpen (CreateBookingCommand's other required
    // slot-level fact): the batch query above returns FeedSlotDto, which carries no Status, so this goes
    // straight to the repository for the one full aggregate instead. Null is FAIL-CLOSED, same contract as
    // FindStartUtcAsync above and for the same reason: a slot this tenant does not have must refuse, not
    // proceed as if it were open.
    public async Task<SlotBookingFacts?> FindBookingFactsAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        var slot = await _repository.FindAsync(new ScheduleSlotId(slotId), tenantId, cancellationToken).ConfigureAwait(false);
        return slot is null || slot.TimeRange is null
            ? null
            : new SlotBookingFacts(slot.ScheduledRange.StartUtc, slot.Status == ScheduleSlotStatus.BookingOpen,
                slot.EventType == ScheduleEventType.Individual, slot.Format, slot.Owner.Kind == SlotOwnerKind.Practitioner, slot.IsConfidential,
                slot.Discipline, slot.PriceKopecks, slot.EventType.ToString());
    }
}

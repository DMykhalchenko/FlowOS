// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// Where a class of the leader happens (D25-T2): with no studio at all («особисто»), in a space the leader hosts, or in a studio that is somebody else's.
public enum LeaderClassPlace
{
    Personal = 1,
    OwnSpace = 2,
    Studio = 3,
}

// Who the class's money belongs to (D25-T2, «оплата простору / вам / студії»): the SlotOwner, the entitlement authority (DEC-094).
public enum LeaderClassPaidTo
{
    Leader = 1,
    OwnSpace = 2,
    Studio = 3,
}

// DEC-269 (D25-K2): one class of a leader, cut to what the leader may read. TenantId is where the class is, Capacity is set only for a class that is the leader's own (their own class, or one in a space
// they host); for a class of a foreign studio it is null, because the places of someone else's class are that studio's data. A foreign studio contributes the date and the class — the fact «я там вів» — and nothing else:
// no price, hall, description, roster or booking.
public sealed record LeaderClassDto(
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    Guid? TenantId,
    LeaderClassPlace Place,
    LeaderClassPaidTo PaidTo,
    int? Capacity);

// #7463 (DEC-269, D25-T1/T2, D25-K2) — the classes a person leads or owns across every organiser in [From, To): «особисто», in the spaces they host (OwnSpaces) and in foreign studios. Only their OWN: a class is the leader's
// when its SlotOwner is them or when one of their linked roster entries leads it, never the studio's whole book. A leader with no account (an instructor) has no ActorId, so no class is ever reached by a name: an instructor has no overview.
// Drafts, cancelled classes and classes waiting for a new time are not classes the leader led.
public sealed record GetLeaderClassesQuery(PlatformActorId LeaderActorId, IReadOnlyCollection<Guid> OwnSpaceIds, DateTimeOffset From, DateTimeOffset To);

public sealed class GetLeaderClassesQueryHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;

    public GetLeaderClassesQueryHandler(IScheduleSlotRepository slots, IStudioInstructorRepository instructors)
    {
        _slots = slots;
        _instructors = instructors;
    }

    public async Task<IReadOnlyList<LeaderClassDto>> HandleAsync(GetLeaderClassesQuery query, CancellationToken cancellationToken)
    {
        var roster = await _instructors.GetByLinkedActorIdsAsync([query.LeaderActorId], cancellationToken).ConfigureAwait(false);

        var slots = await _slots
            .GetOwnedOrLedInWindowAsync(query.LeaderActorId, [.. roster.Select(i => i.Id)], query.From, query.To.AddTicks(-1), cancellationToken)
            .ConfigureAwait(false);

        // A class the leader owns AND leads is read twice by the repository; it is one class. A draft of a request to a foreign studio is not a class yet (DEC-373).
        return slots
            .Where(s => !s.IsHostingRequestDraft
                && s.Status is not (ScheduleSlotStatus.Draft or ScheduleSlotStatus.Cancelled or ScheduleSlotStatus.MovedPending)
                && s.ScheduledRange.StartUtc < query.To)
            .DistinctBy(s => s.Id)
            .Select(s => Cut(s, query.LeaderActorId, query.OwnSpaceIds))
            .OrderBy(c => c.StartUtc)
            .ToList();
    }

    private static LeaderClassDto Cut(ScheduleSlot slot, PlatformActorId leader, IReadOnlyCollection<Guid> ownSpaces)
    {
        var ownedByLeader = slot.Owner.Kind == SlotOwnerKind.Practitioner && slot.Owner.Id == leader.Value;
        var place = slot.TenantId is not { } tenant ? LeaderClassPlace.Personal : ownSpaces.Contains(tenant.Value) ? LeaderClassPlace.OwnSpace : LeaderClassPlace.Studio;
        var paidTo = ownedByLeader ? LeaderClassPaidTo.Leader : slot.Owner.Kind == SlotOwnerKind.Studio && ownSpaces.Contains(slot.Owner.Id) ? LeaderClassPaidTo.OwnSpace : LeaderClassPaidTo.Studio;
        var capacityIsTheirs = ownedByLeader || place is LeaderClassPlace.OwnSpace;

        return new LeaderClassDto(
            slot.Id.Value, slot.Title, slot.ScheduledRange.StartUtc, slot.TenantId?.Value, place, paidTo, capacityIsTheirs ? slot.Capacity : null);
    }
}

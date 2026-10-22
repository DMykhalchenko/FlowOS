// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Entities;

// DEC-377 / #8294 — what one person is to one occurrence (leads it, is booked on it, is queued for it), worked out when the fact
// happens and stored, so «Календар», «Актуальне» and the detail read it with one query by person and period instead of
// assembling it from several modules at every open.
//
// A READ MODEL, not an aggregate: it raises no events and owns no rule of its own, it is written only from the outbox
// handlers in Web and can be rebuilt from the events. IPlatformOwned and no TenantId on purpose — the row belongs to the
// person (DEC-011); the space of an occurrence is read from SlotId. Keyed by (person, occurrence), so a redelivered event
// lands on the one row, and a row with no flag left is deleted rather than kept empty.
public sealed class PersonOccurrenceRelation : IPlatformOwned
{
    public PlatformActorId ActorId { get; private set; }
    public ScheduleSlotId SlotId { get; private set; }
    public OccurrenceRelationFlags Flags { get; private set; }
    public DateTimeOffset StartUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public bool IsEmpty => Flags == OccurrenceRelationFlags.None;

    // Required by EF Core for materialization.
    private PersonOccurrenceRelation() { }

    private PersonOccurrenceRelation(PlatformActorId actorId, ScheduleSlotId slotId, OccurrenceRelationFlags flags, DateTimeOffset startUtc, DateTimeOffset nowUtc)
    {
        ActorId = actorId;
        SlotId = slotId;
        Flags = flags;
        StartUtc = startUtc;
        UpdatedAtUtc = nowUtc;
    }

    public static PersonOccurrenceRelation Begin(
        PlatformActorId actorId, ScheduleSlotId slotId, OccurrenceRelationFlags flag, DateTimeOffset startUtc, DateTimeOffset nowUtc)
    {
        RequireSingleFlag(flag);
        return new PersonOccurrenceRelation(actorId, slotId, flag, startUtc, nowUtc);
    }

    public void Add(OccurrenceRelationFlags flag, DateTimeOffset startUtc, DateTimeOffset nowUtc)
    {
        RequireSingleFlag(flag);
        Flags |= flag;
        StartUtc = startUtc;
        UpdatedAtUtc = nowUtc;
    }

    public void Remove(OccurrenceRelationFlags flag, DateTimeOffset nowUtc)
    {
        RequireSingleFlag(flag);
        Flags &= ~flag;
        UpdatedAtUtc = nowUtc;
    }

    public void MoveTo(DateTimeOffset startUtc, DateTimeOffset nowUtc)
    {
        StartUtc = startUtc;
        UpdatedAtUtc = nowUtc;
    }

    private static void RequireSingleFlag(OccurrenceRelationFlags flag)
    {
        if (flag == OccurrenceRelationFlags.None || (flag & (flag - 1)) != 0)
            throw new InvalidOperationException("scheduling.occurrence_relation_single_flag_required");
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-377 / #8294 — the writes of the person · occurrence read model. Each is idempotent: the outbox delivers at least once.

// OnlyComing: a backfill must not write rows for classes that already happened (nothing reads them).
public sealed record SetOccurrenceRelationCommand(PlatformActorId ActorId, ScheduleSlotId SlotId, OccurrenceRelationFlags Flag, bool OnlyComing = false);

public sealed record ClearOccurrenceRelationCommand(PlatformActorId ActorId, ScheduleSlotId SlotId, OccurrenceRelationFlags Flag);

// Who leads a slot is read from the slot as it is NOW (its practitioner owner, its instructor with an account), never from the
// event that happened to carry the news: a retried or redelivered older event must not put an old leader back.
public sealed record SyncOccurrenceLeadersCommand(ScheduleSlotId SlotId);

// An instructor linked or unlinked their account: every coming class they lead is re-read.
public sealed record SyncComingLeadersOfInstructorCommand(StudioInstructorId InstructorId);

// The occurrence is gone (cancelled): no person is related to it any more.
public sealed record RemoveOccurrenceRelationsCommand(ScheduleSlotId SlotId);

// The occurrence moved: the start on every row of it follows.
public sealed record RefreshOccurrenceStartCommand(ScheduleSlotId SlotId);

public sealed record ReassignOccurrenceRelationsOnMergeCommand(Guid SurvivorAccountId, Guid RetiredAccountId);

public sealed record EraseOccurrenceRelationsCommand(PlatformActorId ActorId);

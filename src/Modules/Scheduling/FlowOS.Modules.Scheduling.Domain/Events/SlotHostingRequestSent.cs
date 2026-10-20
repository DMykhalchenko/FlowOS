// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// DEC-249 D21-K1 — a teacher asked to run a class in a foreign studio. The studio's «Потребує дії» ActionItem
// is created from this (StartUtc is its deadline). Carries only primitives — never the ProposedClass spec or a
// SlotOrganizer — so the outbox's ordinal-serialisation trap stays dormant (the discipline ScheduleSlot follows).
public sealed record SlotHostingRequestSent(
    SlotHostingRequestId RequestId,
    TenantId TenantId,
    PlatformActorId RequesterActorId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset OccurredAt);

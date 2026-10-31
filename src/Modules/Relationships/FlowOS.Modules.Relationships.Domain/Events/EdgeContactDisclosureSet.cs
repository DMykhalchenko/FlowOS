// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

// DEC-283 — carries the CHOICE for one channel on one edge (null = back to the global setting), never the
// phone or email value: this event feeds the transactional outbox (ADR-0015).
public sealed record EdgeContactDisclosureSet(
    TeacherStudentEdgeId EdgeId,
    PlatformActorId TeacherId,
    PlatformActorId StudentId,
    TeacherContactDisclosureKind Channel,
    bool? Show,
    DateTimeOffset OccurredAtUtc);

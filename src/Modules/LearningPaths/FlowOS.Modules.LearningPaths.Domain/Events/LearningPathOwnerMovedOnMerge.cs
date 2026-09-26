// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Domain.Events;

// #6305, DEC-137 §4/§6 — this module's step of the orchestrated account merge: a teacher-owned plan
// moves onto the survivor. Studio-owned plans are never touched; their owner is a tenant, not a person.
// Slug is carried because a collision with one of the survivor's own plans re-slugs this one.
public sealed record LearningPathOwnerMovedOnMerge(
    LearningPathId PathId,
    PlatformActorId SurvivorActorId,
    PlatformActorId RetiredActorId,
    string Slug,
    DateTimeOffset OccurredAt);

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

public sealed record SessionInterestRequested(
    SessionInterestRequestId RequestId,
    PlatformActorId StudentId,
    PlatformActorId PractitionerId,
    RequestedWindow Window,
    SessionFormat Format,
    string? Note,
    Guid? StudioHintId,
    DateTimeOffset OccurredAtUtc,
    string? Discipline = null);

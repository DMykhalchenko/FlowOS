// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

public sealed record SessionInterestDeclined(
    SessionInterestRequestId RequestId,
    PlatformActorId StudentId,
    PlatformActorId? PractitionerId,
    DateTimeOffset OccurredAtUtc);

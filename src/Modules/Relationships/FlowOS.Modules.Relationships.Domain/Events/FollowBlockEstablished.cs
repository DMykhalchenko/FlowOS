// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

public sealed record FollowBlockEstablished(
    FollowBlockId BlockId,
    PlatformActorId BlockerId,
    PlatformActorId BlockedId,
    DateTimeOffset OccurredAtUtc);

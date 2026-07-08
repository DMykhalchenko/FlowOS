using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

public sealed record FollowEstablished(
    FollowEdgeId EdgeId,
    PlatformActorId FollowerId,
    PlatformActorId FollowedId,
    DateTimeOffset OccurredAtUtc);

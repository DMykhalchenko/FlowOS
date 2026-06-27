using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

public sealed record StudentLocationSet(
    PlatformActorId ActorId,
    StudentProfileId ProfileId,
    string City,
    DateTimeOffset OccurredAt);

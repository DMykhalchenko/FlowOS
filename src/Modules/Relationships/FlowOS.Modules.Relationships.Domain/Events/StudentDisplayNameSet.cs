using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

public sealed record StudentDisplayNameSet(
    PlatformActorId ActorId,
    StudentProfileId ProfileId,
    string DisplayName,
    DateTimeOffset OccurredAt);

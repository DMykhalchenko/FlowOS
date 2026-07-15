using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Domain.Events;

public sealed record PractitionerBioSet(
    PlatformActorId ActorId,
    PractitionerProfileId ProfileId,
    DateTimeOffset OccurredAt);

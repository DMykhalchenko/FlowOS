using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Domain.Events;

public sealed record DisciplineMasteryOpened(
    PlatformActorId ActorId,
    DateTimeOffset OccurredAt);

using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Domain.Events;

public sealed record DisciplineMasteryBaseGranted(
    PlatformActorId ActorId,
    string DisciplineName,
    int Units,
    DateTimeOffset OccurredAt);

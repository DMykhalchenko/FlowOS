using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

public sealed record StudentEdgeEstablished(
    StudentTeacherEdgeId EdgeId,
    PlatformActorId StudentId,
    PlatformActorId TeacherId,
    DateTimeOffset OccurredAtUtc);

using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

public sealed record StudentStudioEdgeEstablished(
    StudentStudioEdgeId EdgeId,
    PlatformActorId StudentId,
    TenantId StudioId,
    DateTimeOffset OccurredAtUtc);

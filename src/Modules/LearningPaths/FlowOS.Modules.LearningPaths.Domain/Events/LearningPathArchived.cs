using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Domain.Events;

public sealed record LearningPathArchived(
    TenantId TenantId, LearningPathId PathId, DateTimeOffset OccurredAt);

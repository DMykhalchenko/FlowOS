// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Domain.Events;

public sealed record LearningPathCreated(
    TenantId? TenantId, PlanOwner Owner, LearningPathId PathId, string Slug, string Title, DateTimeOffset OccurredAt);

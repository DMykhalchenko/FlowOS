// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Domain.Events;

public sealed record StepCompleted(
    TenantId TenantId,
    EnrollmentId EnrollmentId,
    LearningPathId LearningPathId,
    Guid ClientId,
    StepId StepId,
    DateTimeOffset OccurredAt);

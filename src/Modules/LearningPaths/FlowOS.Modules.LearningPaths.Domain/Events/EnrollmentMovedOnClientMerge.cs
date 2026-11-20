// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Domain.Events;

// #7486 / DEC-277 item 5 — an enrolment of a studio plan follows its person: the host merged two clients and the retired client's enrolment now
// names the survivor. Ids only, no personal data.
public sealed record EnrollmentMovedOnClientMerge(
    TenantId? TenantId,
    EnrollmentId EnrollmentId,
    LearningPathId LearningPathId,
    Guid SurvivorClientId,
    Guid RetiredClientId,
    DateTimeOffset OccurredAt);

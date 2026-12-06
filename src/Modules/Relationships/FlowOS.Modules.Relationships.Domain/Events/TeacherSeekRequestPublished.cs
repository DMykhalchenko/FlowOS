// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

public sealed record TeacherSeekRequestPublished(
    TeacherSeekRequestId RequestId,
    TenantId TenantId,
    string Discipline,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset OccurredAtUtc);

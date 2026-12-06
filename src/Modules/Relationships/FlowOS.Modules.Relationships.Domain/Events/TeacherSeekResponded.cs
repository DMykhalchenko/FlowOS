// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

public sealed record TeacherSeekResponded(
    TeacherSeekRequestId RequestId,
    TenantId TenantId,
    PlatformActorId TeacherId,
    DateTimeOffset OccurredAtUtc);

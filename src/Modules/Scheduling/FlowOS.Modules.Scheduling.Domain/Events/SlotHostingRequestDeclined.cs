// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// The studio declined the request. The teacher is told the outcome; the studio's ActionItem is resolved.
public sealed record SlotHostingRequestDeclined(
    SlotHostingRequestId RequestId,
    TenantId TenantId,
    PlatformActorId RequesterActorId,
    string ReasonCode,
    DateTimeOffset OccurredAt);

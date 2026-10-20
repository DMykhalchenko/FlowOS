// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// DEC-255 D21-K11 — a sweeper moved a Pending request past its deadline (the class start) to Expired. The teacher
// is told; the studio's ActionItem is closed as expired.
public sealed record SlotHostingRequestExpired(
    SlotHostingRequestId RequestId,
    TenantId TenantId,
    PlatformActorId RequesterActorId,
    DateTimeOffset OccurredAt);

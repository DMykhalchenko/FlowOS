// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// Either party withdrew the request while it was still Pending (the teacher retracts, or the studio declines to
// wait). CancelledBy records which. The studio's ActionItem is resolved.
public sealed record SlotHostingRequestCancelled(
    SlotHostingRequestId RequestId,
    TenantId TenantId,
    PlatformActorId RequesterActorId,
    HostingParty CancelledBy,
    string ReasonCode,
    DateTimeOffset OccurredAt);

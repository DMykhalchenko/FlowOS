// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HostLeases;

namespace FlowOS.Modules.Leasing.Domain.Events;

// The grant stops authorising the NEXT create. It strips no ownership already written — a SlotOwner is
// fixed at slot creation, exactly as Order.Payee is fixed at booking confirmation (DEC-098).
public sealed record HostLeaseEnded(
    HostLeaseId HostLeaseId,
    TenantId TenantId,
    PlatformActorId GranteeActorId,
    Guid? HallId,
    string ReasonCode,
    DateTimeOffset OccurredAt);

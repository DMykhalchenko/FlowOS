// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Domain.Events;

// The price is the SNAPSHOT taken at confirmation (D18-C1): a later change of the hall's terms does not reprice it.
public sealed record HallRentalConfirmed(
    HallRentalRequestId RequestId,
    TenantId TenantId,
    PlatformActorId RequesterActorId,
    Guid HallId,
    DateTimeOffset WindowStartUtc,
    DateTimeOffset WindowEndUtc,
    long PriceKopecks,
    HostLeaseId HostLeaseId,
    DateTimeOffset OccurredAt);

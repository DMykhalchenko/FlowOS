// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Domain.Events;

public sealed record HallRentalRequested(
    HallRentalRequestId RequestId,
    TenantId TenantId,
    PlatformActorId RequesterActorId,
    Guid HallId,
    DateTimeOffset WindowStartUtc,
    DateTimeOffset WindowEndUtc,
    DateTimeOffset OccurredAt);

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HostLeases;

namespace FlowOS.Modules.Leasing.Domain.Events;

public sealed record HostLeaseProposed(
    HostLeaseId HostLeaseId,
    TenantId TenantId,
    PlatformActorId GranteeActorId,
    Guid? HallId,
    DateTimeOffset EffectiveFromUtc,
    DateTimeOffset EffectiveToUtc,
    long RateKopecks,
    DateTimeOffset OccurredAt);

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Domain.Tenants;

public sealed record TenantSuspended(TenantId TenantId, string Actor, string Reason, DateTimeOffset OccurredAtUtc);
public sealed record TenantActivated(TenantId TenantId, string Actor, DateTimeOffset OccurredAtUtc);
public sealed record TenantDeactivated(TenantId TenantId, string Actor, string Reason, DateTimeOffset OccurredAtUtc);
public sealed record StudioSettingsUpdated(TenantId TenantId, string Actor, DateTimeOffset OccurredAtUtc);

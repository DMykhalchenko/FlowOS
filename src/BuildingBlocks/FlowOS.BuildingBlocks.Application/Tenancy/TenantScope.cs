// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Tenancy;

public readonly record struct TenantScope(TenantScopeKind Kind, TenantId? TenantId)
{
    public static TenantScope None => new(TenantScopeKind.None, null);

    public static TenantScope Global => new(TenantScopeKind.Global, null);

    public static TenantScope ForTenant(TenantId tenantId) => new(TenantScopeKind.Tenant, tenantId);

    public bool IsTenantScope => Kind == TenantScopeKind.Tenant && TenantId.HasValue;

    public bool IsGlobalScope => Kind == TenantScopeKind.Global;
}

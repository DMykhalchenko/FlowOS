// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Application.Tenancy;

public static class TenantScopeGuard
{
    public static TenantId RequireTenant(ITenantContextAccessor tenantContextAccessor)
    {
        ArgumentNullException.ThrowIfNull(tenantContextAccessor);

        if (tenantContextAccessor.Current.Scope.IsTenantScope)
        {
            return tenantContextAccessor.Current.TenantId;
        }

        throw new TenantContextMissingException();
    }

    public static void EnsureTenantAccess(ITenantContextAccessor tenantContextAccessor, ITenantOwned tenantOwned)
    {
        ArgumentNullException.ThrowIfNull(tenantContextAccessor);
        ArgumentNullException.ThrowIfNull(tenantOwned);

        var currentTenantId = RequireTenant(tenantContextAccessor);
        if (tenantOwned.TenantId != currentTenantId)
        {
            throw new TenantScopeViolationException();
        }
    }

    // DEC-119 — the first INullableTenantOwned (DEC-109) caller of this guard: Booking. A null
    // TenantId is never a match for any live tenant scope, so it falls straight into the same
    // violation the non-nullable overload throws — a venue-less resource has no tenant to be "in
    // scope" for, and accessing one through a tenant context is exactly the access this guard exists
    // to deny.
    public static void EnsureTenantAccess(ITenantContextAccessor tenantContextAccessor, INullableTenantOwned tenantOwned)
    {
        ArgumentNullException.ThrowIfNull(tenantContextAccessor);
        ArgumentNullException.ThrowIfNull(tenantOwned);

        var currentTenantId = RequireTenant(tenantContextAccessor);
        if (tenantOwned.TenantId != currentTenantId)
        {
            throw new TenantScopeViolationException();
        }
    }

    public static void RequireGlobal(ITenantContextAccessor tenantContextAccessor)
    {
        ArgumentNullException.ThrowIfNull(tenantContextAccessor);

        if (!tenantContextAccessor.Current.Scope.IsGlobalScope)
        {
            throw new TenantScopeViolationException("tenant.global_scope_required");
        }
    }
}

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

    public static void RequireGlobal(ITenantContextAccessor tenantContextAccessor)
    {
        ArgumentNullException.ThrowIfNull(tenantContextAccessor);

        if (!tenantContextAccessor.Current.Scope.IsGlobalScope)
        {
            throw new TenantScopeViolationException("tenant.global_scope_required");
        }
    }
}

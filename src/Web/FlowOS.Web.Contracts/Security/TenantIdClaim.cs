// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Web.Security;

/// <summary>The studio a signed-in person acts in, as the sign-in wrote it into the claims.</summary>
public static class TenantIdClaim
{
    private const string TenantIdClaimType = "tenant_id";
    private const string TenantIdAlternateClaimType = "tenantId";

    public static bool TryGet(ClaimsPrincipal user, out TenantId tenantId)
    {
        var rawTenantId = user.FindFirstValue(TenantIdClaimType)
            ?? user.FindFirstValue(TenantIdAlternateClaimType);

        return TenantId.TryParse(rawTenantId, out tenantId);
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Integrations.Domain.AdsConversions;

/// <summary>A visitor's permission to a space. One row per space and visitor.</summary>
public sealed class SpaceAdClickPermission : AdClickPermission, ITenantOwned
{
    public TenantId TenantId { get; private set; }

    private SpaceAdClickPermission() { }

    public static SpaceAdClickPermission Of(TenantId tenantId, Guid visitorKey)
    {
        var permission = new SpaceAdClickPermission { TenantId = tenantId };
        permission.For(visitorKey);
        return permission;
    }
}

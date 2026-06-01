using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Modules.Platform.Domain.Identity;

public sealed class FlowOSUser : IdentityUser<Guid>
{
    // Null for platform-scoped users (PlatformOwner, PlatformAdmin, etc.).
    // Non-null for studio users scoped to a specific tenant.
    public TenantId? TenantId { get; private set; }

    private FlowOSUser() { }

    public static FlowOSUser CreatePlatformUser(string email) =>
        new() { Id = Guid.NewGuid(), Email = email, UserName = email };

    public static FlowOSUser CreateTenantUser(string email, TenantId tenantId) =>
        new() { Id = Guid.NewGuid(), Email = email, UserName = email, TenantId = tenantId };
}

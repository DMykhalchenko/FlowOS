using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Media;

/// <summary>
/// The through-app serving isolation contract (ADR-0011 §3). Tenant-owned media is readable only
/// within its owning tenant; platform-owned media (avatars/profiles) is platform-global and
/// readable by any authenticated caller. A cross-tenant request, or a non-tenant request reaching
/// tenant-owned media, is denied — the endpoint maps a denial to 404 (never reveal that the
/// object exists). Pure function — no HTTP, no business invariants.
/// </summary>
public static class MediaAccessPolicy
{
    public static bool IsReadable(MediaScope owner, TenantId? currentTenant) =>
        owner.Kind switch
        {
            MediaOwnerKind.Tenant => currentTenant == owner.AsTenantId(),
            MediaOwnerKind.Platform => true,
            _ => false,
        };
}

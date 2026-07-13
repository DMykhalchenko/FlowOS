using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Modules.Platform.Domain.Identity;

public sealed class FlowOSUser : IdentityUser<Guid>
{
    // Null for platform-scoped users (PlatformOwner, PlatformAdmin, etc.).
    // Non-null for studio users scoped to a specific tenant.
    public TenantId? TenantId { get; private set; }

    // First-touch UTM/referrer attribution captured client-side before this account existed
    // (docs/architecture/seo-analytics-attribution.md). Null when the visitor arrived with no
    // campaign context (direct/organic) or the capture utility never ran (e.g. seeded accounts).
    public AttributionInfo? Attribution { get; private set; }

    // WHICH FACET THIS PERSON IS CURRENTLY WEARING (#2583) — one of FlowOSRoles.FacetRoles, or null
    // for "not chosen yet" (fall back to the default).
    //
    // It lives on the PERSON, not in the browser, because that is what it is: a teacher is a teacher on
    // their phone too. It was previously held only in ActiveFacetState, which is Scoped — and in Blazor
    // Server one scope is one CIRCUIT, so every full page load handed the user a brand-new object and
    // silently made them a Student again. The rule it now keeps is not new: "the selected role persists
    // until the next EXPLICIT switch" (owner ruling 2026-07-08, quoted in MainLayout) — it was simply
    // never true across a reload.
    //
    // A stored facet is a LENS, never an authorisation: whoever reads it must still check the person
    // actually holds that role, because roles can be revoked after the choice was made.
    public string? ActiveFacetRole { get; private set; }

    private FlowOSUser() { }

    public static FlowOSUser CreatePlatformUser(string email, AttributionInfo? attribution = null) =>
        new() { Id = Guid.NewGuid(), Email = email, UserName = email, Attribution = attribution };

    public static FlowOSUser CreateTenantUser(string email, TenantId tenantId, AttributionInfo? attribution = null) =>
        new() { Id = Guid.NewGuid(), Email = email, UserName = email, TenantId = tenantId, Attribution = attribution };

    // Assigns the owning tenant to a platform user that does not yet have one (e.g. a
    // pre-existing account creating its first studio). A user's tenant is set once.
    public void AssignTenant(TenantId tenantId)
    {
        if (TenantId is not null)
            throw new InvalidOperationException("user.tenant_already_assigned");

        TenantId = tenantId;
    }

    // The person explicitly chose a facet to wear (#2583). Only a FACET role can be worn: PlatformAdmin
    // and its siblings are authorisation, not a hat, and a shell that tried to render them as one would
    // be asking for a surface that does not exist.
    public void SetActiveFacet(string facetRole)
    {
        if (!FlowOSRoles.FacetRoles.Contains(facetRole))
            throw new InvalidOperationException("user.invalid_facet");

        ActiveFacetRole = facetRole;
    }
}

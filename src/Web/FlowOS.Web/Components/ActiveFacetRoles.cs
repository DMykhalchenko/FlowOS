// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Security;

namespace FlowOS.Web.Components;

// "Which roles are in effect RIGHT NOW" — the one place that answers it.
//
// IClientPermissionCheck made "which POLICY backs this control" impossible to hand-roll, after the same
// drift bit five times (#637, #1067, #1272, #1831, #2647). This is that fix one level up, and it exists
// because the level above kept being hand-rolled anyway: a raw IsAuthorizedAsync answers "does this
// account hold the role ANYWHERE", which is a DIFFERENT question from "is that facet the one active
// right now" — and four surfaces answered the first while meaning the second (#2762). Nobody forgot the
// rule; each site DERIVED it again by hand, and most derived it wrong.
//
// Roles never mix (#2061/#2072): the facet switch is the only separator, so the effective role set is
// Student + AT MOST the active creator facet — never the union of every facet the account holds.
public sealed class ActiveFacetRoles
{
    private readonly ActiveFacetState _facets;
    private readonly IClientPermissionCheck _permissions;

    public ActiveFacetRoles(ActiveFacetState facets, IClientPermissionCheck permissions)
    {
        _facets = facets;
        _permissions = permissions;
    }

    // A surface that resolves a facet-scoped answer in OnInitializedAsync MUST subscribe. ActiveFacetState
    // is Scoped and MainLayout restores the person's stored facet asynchronously (#2583), so a page's own
    // OnInitializedAsync routinely runs while Active is still null. Without the subscription, the only way
    // a surface can look right after F5 is to fall back to raw role membership — which is the very bug
    // this type removes. PractitionerProfilePage did exactly that, and its raw fallback was load-bearing:
    // it hid the missing subscription, and showed a Teacher-active host the HOST profile (#2762).
    public event Action? Changed
    {
        add => _facets.Changed += value;
        remove => _facets.Changed -= value;
    }

    // Is this the facet the person is wearing right now? Held AND active. This is the question a surface
    // asks before showing, offering, or enabling ANYTHING facet-scoped.
    public async Task<bool> IsActiveAsync(ClaimsPrincipal user, AppFacet facet) =>
        _facets.Active == facet && await HoldsAsync(user, facet).ConfigureAwait(false);

    // Does the account hold this facet AT ALL, whichever one is active? Only two callers may legitimately
    // ask: the facet SWITCHER (which hats are in the wardrobe) and facet ACTIVATION (which can you still
    // put on). For anything a surface shows, the question is IsActiveAsync — see ActiveFacetGateGuardTests,
    // which fails the build for any other caller.
    public async Task<bool> HoldsAsync(ClaimsPrincipal user, AppFacet facet) => facet switch
    {
        // Everyone is a consumer — the student facet is not activated, it is simply had (page-canon §1).
        AppFacet.Student => true,
        AppFacet.Teacher => await _permissions.IsAuthorizedAsync(user, AuthorizationPolicies.Practitioner).ConfigureAwait(false),
        AppFacet.Host => await _permissions.IsAuthorizedAsync(user, AuthorizationPolicies.StudioStaff).ConfigureAwait(false),
        _ => false,
    };

    // The roles the person HAS, whichever facet was last worn (D52-N1: «Активної ролі немає. Одна людина, без режимів»).
    // The chrome — rail, dock, menu — is built from this, so it never depends on the last implicit switch (#9332).
    // Both creator roles are returned when both are held: the feed policy lets Host win over Teacher then, which is
    // the «набір простору» of the canon, and the teaching places stay in the menu.
    public async Task<IReadOnlyList<string>> HeldRolesAsync(ClaimsPrincipal user)
    {
        var roles = new List<string> { FlowOSRoles.Student };
        if (await HoldsAsync(user, AppFacet.Teacher).ConfigureAwait(false))
            roles.Add(FlowOSRoles.Teacher);
        if (await HoldsAsync(user, AppFacet.Host).ConfigureAwait(false))
            roles.Add(FlowOSRoles.Host);
        return roles;
    }

    // The roles of one facet's view — Student plus that facet's creator role when the person holds it. A page that opens a cell the
    // person's default view does not own (FeedPage's `?group=`) reads through this instead of switching anything (D52-N1 / #9332).
    public async Task<IReadOnlyList<string>> RolesForFacetAsync(ClaimsPrincipal user, AppFacet facet)
    {
        var roles = new List<string> { FlowOSRoles.Student };
        if (facet == AppFacet.Teacher && await HoldsAsync(user, AppFacet.Teacher).ConfigureAwait(false))
            roles.Add(FlowOSRoles.Teacher);
        else if (facet == AppFacet.Host && await HoldsAsync(user, AppFacet.Host).ConfigureAwait(false))
            roles.Add(FlowOSRoles.Host);
        return roles;
    }

    // The role set the ACTIVE facet grants — the union a data loader should scope itself to. Unresolved
    // (Active still null) yields the consumer set alone: a surface must never show a creator control
    // before it knows it is wearing that hat, and it re-resolves when Changed fires.
    public async Task<IReadOnlyList<string>> EffectiveRolesAsync(ClaimsPrincipal user)
    {
        var roles = new List<string> { FlowOSRoles.Student };

        if (await IsActiveAsync(user, AppFacet.Teacher).ConfigureAwait(false))
            roles.Add(FlowOSRoles.Teacher);
        else if (await IsActiveAsync(user, AppFacet.Host).ConfigureAwait(false))
            roles.Add(FlowOSRoles.Host);

        return roles;
    }
}

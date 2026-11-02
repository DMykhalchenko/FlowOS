// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Security;

namespace FlowOS.Web.Components;

// «Which roles does this person have» — the one place that answers it (D52-N1 / DEC-395: there is no active role).
//
// IClientPermissionCheck made "which POLICY backs this control" impossible to hand-roll, after the same drift bit five times
// (#637, #1067, #1272, #1831, #2647). This is that fix one level up. Until #9332 it also answered «which facet is the one worn
// right now», from a per-circuit state a switcher set, and the chrome followed whatever the last implicit switch left on; the
// state is gone, so every question is now «what does the person HOLD» (HoldsAsync / HeldRolesAsync), «what view does a page open
// by default» (DefaultViewRolesAsync) or «what view does THIS cell need» (RolesForFacetAsync).
public sealed class ActiveFacetRoles
{
    private readonly IClientPermissionCheck _permissions;

    public ActiveFacetRoles(IClientPermissionCheck permissions) => _permissions = permissions;

    // Does the account hold this facet's role? Everyone is a consumer — the student facet is not activated, it is simply had (page-canon §1).
    public async Task<bool> HoldsAsync(ClaimsPrincipal user, AppFacet facet) => facet switch
    {
        AppFacet.Student => true,
        AppFacet.Teacher => await _permissions.IsAuthorizedAsync(user, AuthorizationPolicies.Practitioner).ConfigureAwait(false),
        AppFacet.Host => await _permissions.IsAuthorizedAsync(user, AuthorizationPolicies.StudioStaff).ConfigureAwait(false),
        _ => false,
    };

    // The roles the person HAS. The chrome — rail, dock, menu — is built from this, so it never depends on the path taken (#9332).
    // Both creator roles are returned when both are held: the feed policy lets Host win over Teacher then, which is the «набір простору»
    // of the canon, and the teaching places stay in the menu.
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
    // person's default view does not own (FeedPage's `?group=`) reads through this instead of switching anything.
    public async Task<IReadOnlyList<string>> RolesForFacetAsync(ClaimsPrincipal user, AppFacet facet)
    {
        var roles = new List<string> { FlowOSRoles.Student };
        if (facet == AppFacet.Teacher && await HoldsAsync(user, AppFacet.Teacher).ConfigureAwait(false))
            roles.Add(FlowOSRoles.Teacher);
        else if (facet == AppFacet.Host && await HoldsAsync(user, AppFacet.Host).ConfigureAwait(false))
            roles.Add(FlowOSRoles.Host);
        return roles;
    }

    // The facet a page opens on when nothing asks for another: the space when the person owns one, else the teaching, else the consumer view.
    // Same precedence as the rail, so the default view and the rail never disagree.
    public async Task<AppFacet> DefaultFacetAsync(ClaimsPrincipal user)
    {
        if (await HoldsAsync(user, AppFacet.Host).ConfigureAwait(false))
            return AppFacet.Host;
        return await HoldsAsync(user, AppFacet.Teacher).ConfigureAwait(false) ? AppFacet.Teacher : AppFacet.Student;
    }

    // The role set of the default view: Student plus the creator role of the default facet. A surface that lists cells (the feed, the calendar,
    // the menu search, the tile grid) reads this when the address names no other view.
    public async Task<IReadOnlyList<string>> DefaultViewRolesAsync(ClaimsPrincipal user) =>
        await RolesForFacetAsync(user, await DefaultFacetAsync(user).ConfigureAwait(false)).ConfigureAwait(false);
}

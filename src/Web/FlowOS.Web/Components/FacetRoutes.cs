// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

// The home destination for a facet — where activating/switching to it lands the user (page-canon §1).
// Shared by the top-bar switcher (MainLayout) and the settings-side switcher (RolesSettingsBody) so
// the mapping lives in one place.
public static class FacetRoutes
{
    public static string Home(AppFacet facet) => facet switch
    {
        AppFacet.Teacher => "/practitioner/profile",
        AppFacet.Host => "/calendar",
        _ => "/me/feed",
    };

    // The role-profile destination for a facet (page-canon §5a) — shared profile page for
    // Teacher/Host, the student projection otherwise. Used by the nav-dock's «Профіль» key so it
    // always agrees with the top-bar's active-facet label (#1928).
    public static string Profile(AppFacet facet) => facet switch
    {
        AppFacet.Teacher or AppFacet.Host => "/practitioner/profile",
        _ => "/me/profile",
    };

    // The settings-ring destination for a facet (#2908) — the account menu's single «Налаштування»
    // entry routes here by the ACTIVE facet, so a host lands on their studio ring (personal + studio
    // categories, owner-grouped) and a student/teacher on their personal ring. The three routes survive
    // as deep-link targets; only the menu entry unifies (not #1890 route unification).
    public static string Settings(AppFacet facet) => facet switch
    {
        AppFacet.Host => "/admin/settings",
        AppFacet.Teacher => "/practitioner/settings",
        _ => "/me/settings",
    };
}

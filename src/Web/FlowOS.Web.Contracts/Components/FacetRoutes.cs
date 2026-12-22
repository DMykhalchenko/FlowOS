// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

// The home destination for a facet — where activating/switching to it lands the user (page-canon §1).
// Shared by the top-bar switcher (MainLayout) and the settings-side switcher (RolesSettingsBody) so
// the mapping lives in one place.
public static class FacetRoutes
{
    // The one home for every facet — «Актуальне» (#6368, reversing #6318's /me/workspace, which is no
    // longer a page: the launcher is a sheet the dock's «Меню» raises). Актуальне is role-scoped to the
    // active facet, so a facet switch, a sign-in and a Host activation all land on the same route. The
    // sign-in/activation endpoints read this constant rather than restating the literal.
    public const string Feed = "/me/feed";

    public static string Home(AppFacet facet) => Feed;

    // The profile destination for a facet — shared profile page for Teacher/Host, «Акаунт» otherwise:
    // the student's identity page no approved board draws is gone (22j / 22q, #8337). Used by the
    // nav-dock's «Профіль» key so it always agrees with the top-bar's active-facet label (#1928).
    public static string Profile(AppFacet facet) => facet switch
    {
        AppFacet.Teacher or AppFacet.Host => "/practitioner/profile",
        _ => Account,
    };

    // The ONE settings surface (#6951, epic #6941): the three per-facet rings (/me|/practitioner|/admin/settings)
    // are redirects into it, and which sections it shows is decided by the ACTIVE facet inside the page, not by
    // the route. The account menu's single «Налаштування» entry and the account-key gate both point here.
    public const string Settings = "/settings";

    // The «Акаунт» screen the header avatar leads to (D46-N2, DEC-349, #7655): theme, language, notifications,
    // security, the plan, the platform doors, sign-out. A link, not a menu, so the avatar can carry aria-current.
    public const string Account = "/me/account";
}

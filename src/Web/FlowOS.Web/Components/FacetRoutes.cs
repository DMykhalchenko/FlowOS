namespace FlowOS.Web.Components;

// The home destination for a facet — where activating/switching to it lands the user (page-canon §1).
// Shared by the top-bar switcher (MainLayout) and the settings-side switcher (RolesSettingsBody) so
// the mapping lives in one place.
public static class FacetRoutes
{
    public static string Home(AppFacet facet) => facet switch
    {
        AppFacet.Teacher => "/practitioner/profile",
        AppFacet.Host => "/dashboard",
        _ => "/me/feed",
    };
}

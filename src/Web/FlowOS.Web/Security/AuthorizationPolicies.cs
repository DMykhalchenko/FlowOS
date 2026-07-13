namespace FlowOS.Web.Security;

public static class AuthorizationPolicies
{
    public const string StudioStaff = "studio.staff";
    public const string Practitioner = "practitioner";

    // FacetRoutes.Profile maps both Teacher and Host to /practitioner/profile — the shared role-profile
    // destination (page-canon §5a) — so its authorization must accept either, not Teacher alone.
    public const string PractitionerOrHost = "practitioner-or-host";
}

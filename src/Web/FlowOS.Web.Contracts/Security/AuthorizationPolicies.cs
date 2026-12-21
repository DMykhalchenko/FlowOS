// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Security;

public static class AuthorizationPolicies
{
    public const string StudioStaff = "studio.staff";
    public const string Practitioner = "practitioner";

    /// <summary>
    /// The OWNER of the space — not an administrator (DEC-257). Behind it: the tariff and the invoices, the payment providers, deleting the space.
    /// Host-role gates (<see cref="StudioStaff"/>) admit both; this one admits the owner only.
    /// </summary>
    public const string SpaceOwner = "space.owner";

    // FacetRoutes.Profile maps both Teacher and Host to /practitioner/profile — the shared role-profile
    // destination (page-canon §5a) — so its authorization must accept either, not Teacher alone.
    public const string PractitionerOrHost = "practitioner-or-host";

    /// <summary>
    /// Administering the PLATFORM — not a studio. Required by surfaces that act on platform-global
    /// aggregates (DEC-075), starting with the legal-document authoring surface (#3553/#3567).
    /// </summary>
    /// <remarks>
    /// Host is deliberately not accepted. A Host runs a studio, and a studio is a tenant: letting one
    /// edit the platform's Privacy Policy is the same defect as giving <c>LegalDocument</c> a
    /// <c>TenantId</c>, arriving through authorization instead of through the model.
    ///
    /// Of the two, only <c>PlatformAdmin</c> is granted by anything today; <c>PlatformOwner</c> is
    /// admitted so the higher role is not locked out the day something grants it, and until then it names
    /// a capability no account holds.
    ///
    /// <c>FlowOSRoles.PlatformOwner</c>/<c>PlatformAdmin</c> have existed as constants — correctly
    /// modelled as authorization rather than facets (#2583) — but until this policy nothing granted them
    /// and nothing checked them, so "who may publish a legal instrument" had no answer anywhere in the
    /// product. Granting is <see cref="Account.PlatformAdminSeeder"/>, from configuration.
    /// </remarks>
    public const string PlatformAdmin = "platform.admin";

    /// <summary>
    /// DEC-319 (#7580): the privacy requests and the legal documents — an Owner, an Admin, or a holder of the right «Юрист» at ANY grade
    /// (a Support person with the right reaches them; a Support person without it does not).
    /// </summary>
    public const string PlatformLegal = "platform.legal";

    // DEC-138: the graded operator roles. A policy names the LOWEST role that may act and admits every role
    // at or above it, so each is built from PlatformRoleHierarchy.AtOrAbove and cannot drift from the ranking.
    // PlatformAdmin above is the Admin level and is unchanged; these are the three levels around it.
    public const string PlatformSupport = "platform.support";

    public const string PlatformOperator = "platform.operator";

    public const string PlatformOwner = "platform.owner";
}

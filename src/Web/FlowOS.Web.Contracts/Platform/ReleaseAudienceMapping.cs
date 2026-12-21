// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Releases;

namespace FlowOS.Web.Platform;

/// <summary>
/// #6976 — maps a person's Identity roles to the release-note AUDIENCES they belong to
/// (<see cref="ReleaseAudiences"/>), the decision agreed in team chat 2026-10-05 (Q1-Q5):
/// a <see cref="FlowOSRoles.Teacher"/> is a <c>practitioner</c>, a <see cref="FlowOSRoles.Host"/> is a
/// <c>studio</c>, and everyone else with an account is a <c>client</c>. A person who holds both facets
/// belongs to both audiences; a <b>platform-only</b> account — one whose roles are all platform roles and
/// no facet — belongs to none and is never told (it is an operator login, not a product user).
/// </summary>
/// <remarks>
/// A pure function of the role set, deliberately separate from the Identity query in
/// <see cref="IReleaseAudienceRecipientResolver"/>, so the mapping is unit-testable without a database and
/// the one place that reads Identity has nothing but the query in it.
/// </remarks>
internal static class ReleaseAudienceMapping
{
    public static IReadOnlyCollection<string> AudiencesFor(IReadOnlyCollection<string> roles)
    {
        // Platform-only: a non-empty role set entirely of platform roles is an operator account with no
        // product facet. It has no release audience, and that is the one case that returns empty.
        if (roles.Count > 0 && roles.All(r => FlowOSRoles.PlatformRoles.Contains(r, StringComparer.Ordinal)))
            return [];

        var audiences = new HashSet<string>(StringComparer.Ordinal);
        if (roles.Contains(FlowOSRoles.Teacher, StringComparer.Ordinal))
            audiences.Add(ReleaseAudiences.Practitioner);
        if (roles.Contains(FlowOSRoles.Host, StringComparer.Ordinal))
            audiences.Add(ReleaseAudiences.Studio);

        // Everyone else with an account — a student, or an account with no facet chosen yet — is a client.
        // A teacher or host is NOT also a client: they meet the practitioner/studio audience instead.
        if (audiences.Count == 0)
            audiences.Add(ReleaseAudiences.Client);

        return audiences;
    }
}

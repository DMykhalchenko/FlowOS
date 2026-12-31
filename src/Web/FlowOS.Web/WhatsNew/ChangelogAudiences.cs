// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Releases;
using FlowOS.Web.Platform;

namespace FlowOS.Web.WhatsNew;

internal static class ChangelogAudiences
{
    /// <summary>The audiences the person's roles belong to; none for an account of the platform only.</summary>
    public static IReadOnlyList<ChangelogAudience> Of(ClaimsPrincipal person) =>
        [.. ReleaseAudienceMapping.AudiencesFor([.. person.FindAll(ClaimTypes.Role).Select(c => c.Value)]).Select(Named).Distinct()];

    public static DateOnly? DayOf(DateTimeOffset? viewedAt) => viewedAt is { } at ? DateOnly.FromDateTime(at.UtcDateTime) : null;

    private static ChangelogAudience Named(string audience) => audience switch
    {
        ReleaseAudiences.Practitioner => ChangelogAudience.Practitioner,
        ReleaseAudiences.Studio => ChangelogAudience.Studio,
        _ => ChangelogAudience.Client,
    };
}

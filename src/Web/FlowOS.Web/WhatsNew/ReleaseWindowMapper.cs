// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Releases;
using FlowOS.Modules.Platform.Domain.Releases;

namespace FlowOS.Web.WhatsNew;

// Turns a changelog window read from the deployed image into the platform's own ReleaseWindow, so the Platform
// module never sees the Web-layer changelog types.
internal static class ReleaseWindowMapper
{
    public static ReleaseWindow ToReleaseWindow(ChangelogRelease release) => new(
        release.WindowId,
        [.. release.Entries.Select(e => AudienceName(e.Audience)).Distinct(StringComparer.Ordinal)],
        [.. release.Entries.Select(e => e.IssueNumber).Distinct()]);

    private static string AudienceName(ChangelogAudience audience) => audience switch
    {
        ChangelogAudience.Practitioner => ReleaseAudiences.Practitioner,
        ChangelogAudience.Studio => ReleaseAudiences.Studio,
        _ => ReleaseAudiences.Client,
    };
}

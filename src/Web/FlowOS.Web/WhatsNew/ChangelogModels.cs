// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.WhatsNew;

public enum ChangelogAudience
{
    Practitioner = 0,
    Studio = 1,
    Client = 2,
}

public sealed record ChangelogEntry(ChangelogAudience Audience, string Text, int IssueNumber);

public sealed record ChangelogRelease(string WindowId, DateOnly From, DateOnly To, IReadOnlyList<ChangelogEntry> Entries);

// A week file that does not parse is reported by its window id and never thrown to the page: one bad file
// must not blank the others (spec → Required states).
public sealed record ChangelogLoadResult(IReadOnlyList<ChangelogRelease> Releases, IReadOnlyList<string> FailedWindows);

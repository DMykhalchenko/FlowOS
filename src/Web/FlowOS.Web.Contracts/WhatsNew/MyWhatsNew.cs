// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.WhatsNew;

/// <summary>«Що нового» for one person: the whole changelog, the audiences their roles belong to, and the day of their last visit (null: no visit yet).</summary>
public sealed record MyWhatsNew(
    IReadOnlyList<ChangelogRelease> Releases,
    IReadOnlyList<string> FailedWindows,
    IReadOnlyList<ChangelogAudience> Audiences,
    DateOnly? ViewedOn);

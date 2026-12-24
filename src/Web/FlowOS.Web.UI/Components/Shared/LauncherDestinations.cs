// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.WebUtilities;

namespace FlowOS.Web.Components.Shared;

/// <summary>
/// D52-K17 (owner, 2026-11-12, #8305): «Меню» is lit in the dock on every page a launcher-sheet tile opens — the teacher's and the studio's places
/// (<c>/practitioner/**</c>, <c>/admin/**</c>), the student's «Навчання» pages (D52-X102, #13428) and a feed group other than «Актуальне» (<c>/me/feed?group=…</c>). «Актуальне» (the bare feed or
/// <c>group=actual</c>) and «Календар» keep their own keys, so exactly one key is lit.
/// </summary>
public static class LauncherDestinations
{
    private const string FeedPath = "me/feed";
    private const string ActualGroup = "actual";

    private static readonly string[] PlacePrefixes = ["practitioner/", "admin/"];

    // The tiles of the student's «Навчання» place and «Мої курси»: each page and what opens under it.
    private static readonly string[] LearningPages = ["me/teachers", "me/memberships", "me/payments", "me/plans", "me/requests", "me/settings/disciplines"];

    /// <param name="baseRelativePath">The current address relative to the base, as <c>NavigationManager.ToBaseRelativePath</c> returns it (query included).</param>
    public static bool IsLauncherDestination(string baseRelativePath)
    {
        var query = baseRelativePath.IndexOf('?', StringComparison.Ordinal);
        var path = (query >= 0 ? baseRelativePath[..query] : baseRelativePath).Trim('/');

        if (PlacePrefixes.Any(prefix => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            return true;

        if (LearningPages.Any(page => path.Equals(page, StringComparison.OrdinalIgnoreCase) || path.StartsWith(page + "/", StringComparison.OrdinalIgnoreCase)))
            return true;

        if (!string.Equals(path, FeedPath, StringComparison.OrdinalIgnoreCase) || query < 0)
            return false;

        var group = QueryHelpers.ParseQuery(baseRelativePath[query..]).TryGetValue("group", out var value) ? value.ToString() : string.Empty;
        return group.Length > 0 && !string.Equals(group, ActualGroup, StringComparison.OrdinalIgnoreCase);
    }
}

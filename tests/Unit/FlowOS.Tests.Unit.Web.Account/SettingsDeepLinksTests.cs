using Xunit;
using FlowOS.Web.Components;
using FlowOS.Web.Settings;
using static FlowOS.Web.Settings.SettingsDeepLinks;

namespace FlowOS.Tests.Unit.Web.Account;

public sealed class SettingsDeepLinksTests
{
    // Every `?active=` id the three legacy pages could emit, as it stood before the unified tree (read off the
    // `RefreshCategories` lists of the three SettingsPage files). A legacy id with no entry would 404 a bookmark
    // or an emitted link — the epic's own AC.
    public static TheoryData<LegacyRoute, string> LegacyIds()
    {
        var data = new TheoryData<LegacyRoute, string>();
        foreach (var id in new[] { "security", "personalInfo", "disciplines", "payments", "followers", "teacherChannel", "notifications", "privacy" })
            data.Add(LegacyRoute.Student, id);
        foreach (var id in new[] { "security", "personalInfo", "disciplines", "clients", "googleCalendar", "followers", "bookings", "payments", "subscription", "publicFeed", "notifications", "privacy" })
            data.Add(LegacyRoute.Practitioner, id);
        foreach (var id in new[] { "security", "personalInfo", "privacy", "studio", "spaces", "instructors", "disciplines", "telegram", "messenger", "payments", "integrations", "subscription", "notifications" })
            data.Add(LegacyRoute.Admin, id);
        return data;
    }

    // #7318 (D13-N7) — «Вигляд» moved to «Профіль»: every legacy route's `?active=appearance` lands on the account screen, carrying no query of its own. The positive halves: a sibling id
    // still lands on /settings and the retired one has no entry in any map, so "redirects" is not passing because the old row is still there.
    [Theory]
    [InlineData(LegacyRoute.Student)]
    [InlineData(LegacyRoute.Practitioner)]
    [InlineData(LegacyRoute.Admin)]
    public void TheRetiredAppearanceId_RedirectsToTheAccountScreen(LegacyRoute route)
    {
        Assert.Equal(AccountRoute, RedirectTarget(route, "?active=appearance"));
        Assert.Equal(AccountRoute, RedirectTarget(route, "?active=Appearance"));
        Assert.DoesNotContain(RetiredAppearanceId, MapFor(route).Keys, StringComparer.OrdinalIgnoreCase);
        Assert.StartsWith("/settings", RedirectTarget(route, "?active=security"));
    }

    // #6948 — «Довіра» is no longer a category, so it has no tree id; the legacy practitioner link lands on the
    // private feed cell instead, carrying nothing else (the cell has no query parameters of its own).
    [Theory]
    [InlineData("?active=trust")]
    [InlineData("?active=Trust&gate=x")]
    public void LegacyPractitionerTrustLink_RedirectsToTheFeedCell(string query)
    {
        Assert.Null(Translate(LegacyRoute.Practitioner, "trust"));
        Assert.Equal(TrustCellRoute, RedirectTarget(LegacyRoute.Practitioner, query));
    }

    [Fact]
    public void RetiredPracticeLink_OpensSettingsOnTheFirstCategoryInsteadOfFailing()
    {
        Assert.Null(Translate(LegacyRoute.Practitioner, "practice"));
        Assert.Equal(Route, RedirectTarget(LegacyRoute.Practitioner, "?active=practice"));
    }

    [Fact]
    public void TrustLink_OnAnotherLegacyRoute_IsNotRedirectedToTheCell() =>
        Assert.Equal(Route, RedirectTarget(LegacyRoute.Student, "?active=trust"));

    [Theory]
    [MemberData(nameof(LegacyIds))]
    public void EveryLegacyId_TranslatesToACategoryThatExists(LegacyRoute route, string legacyId)
    {
        var target = Translate(route, legacyId);

        Assert.NotNull(target);
        // A category that became a page of its own (D52-N17) exists as the page, not as a node of the tree.
        Assert.True(SettingsTree.Find(target) is not null || OwnPageFor(target) is not null);
    }

    // The mapping carried over from the #6942 review, verbatim.
    [Theory]
    [InlineData(LegacyRoute.Admin, "studio", "space-profile")]
    [InlineData(LegacyRoute.Practitioner, "bookings", "teacher-bookings")]
    [InlineData(LegacyRoute.Practitioner, "payments", "teacher-payments")]
    [InlineData(LegacyRoute.Practitioner, "subscription", "teacher-subscription")]
    [InlineData(LegacyRoute.Admin, "payments", "space-payments")]
    [InlineData(LegacyRoute.Admin, "subscription", "space-subscription")]
    [InlineData(LegacyRoute.Student, "personalInfo", "profile")]
    [InlineData(LegacyRoute.Student, "disciplines", "disciplines")]
    [InlineData(LegacyRoute.Practitioner, "disciplines", "teach-disciplines")]
    [InlineData(LegacyRoute.Admin, "disciplines", "space-disciplines")]
    public void TheRatifiedRenames(LegacyRoute route, string legacyId, string expected) =>
        Assert.Equal(expected, Translate(route, legacyId));

    [Fact]
    public void TheSameOldId_MeansDifferentThingsOnDifferentRoutes()
    {
        Assert.NotEqual(Translate(LegacyRoute.Student, "disciplines"), Translate(LegacyRoute.Admin, "disciplines"));
    }

    [Theory]
    [InlineData(LegacyRoute.Student, "?active=privacy", "/settings?active=privacy")]
    [InlineData(LegacyRoute.Practitioner, "?active=googleCalendar&google=connected", "/settings?active=google-calendar&google=connected")]
    [InlineData(LegacyRoute.Admin, "?messenger=connected", "/settings?messenger=connected")]
    [InlineData(LegacyRoute.Admin, "?active=integrations", "/settings?active=integrations")]
    [InlineData(LegacyRoute.Student, "", "/settings")]
    [InlineData(LegacyRoute.Student, null, "/settings")]
    public void RedirectTarget_TranslatesTheIdAndKeepsEveryOtherParameter(LegacyRoute route, string? query, string expected) =>
        Assert.Equal(expected, RedirectTarget(route, query));

    [Fact]
    public void RedirectTarget_DropsAnUnknownLegacyId_InsteadOfEchoingIt() =>
        Assert.Equal("/settings", RedirectTarget(LegacyRoute.Student, "?active=nonsense"));

    // The id map is part of the spec (docs/ui/pages/settings/spec.md → «Старі `?active=` → нові») and the spec is
    // what a reader trusts, so a map entry the table does not list — or a table row the code lacks — is drift.
    // This holds the two together, row for row, in both directions.
    [Fact]
    public void TheSpecTable_MatchesTheCode_RowForRow()
    {
        var spec = File.ReadAllLines(Path.Combine(FindRepoRoot(), "docs", "ui", "pages", "settings", "spec.md"));
        var start = Array.FindIndex(spec, l => l.StartsWith("## Старі `?active=` → нові", StringComparison.Ordinal));
        Assert.True(start >= 0, "the id-map section is missing from the settings spec");

        var documented = spec.Skip(start + 1)
            .TakeWhile(l => !l.StartsWith("## ", StringComparison.Ordinal))
            .Where(l => l.StartsWith("| `/", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);

        var inCode = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (route, path) in new[]
                 {
                     (LegacyRoute.Student, "/me/settings"),
                     (LegacyRoute.Practitioner, "/practitioner/settings"),
                     (LegacyRoute.Admin, "/admin/settings"),
                 })
            foreach (var (legacy, target) in MapFor(route))
                inCode.Add($"| `{path}` | `{legacy}` | `{target}` |");

        Assert.Empty(inCode.Except(documented));
        Assert.Empty(documented.Except(inCode));
    }

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}

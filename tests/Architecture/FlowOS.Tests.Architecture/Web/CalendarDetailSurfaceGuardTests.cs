// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

// #8201 C2e — owner 2026-10-21 (D13-L5, #7310): the calendar's open-class panel has no colour of its own. Its surface is the sheet gradient of the page's bottom tone, defined once per theme in
// radzen-theme.css, so the dark theme follows the light one by construction. A literal colour or a bare --paper-2 here is how the panel came out as a flat slab in dark (staging, 2026-10-21 22:47).
public sealed class CalendarDetailSurfaceGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string Read(params string[] path) => File.ReadAllText(Path.Combine([RepoRoot, .. path]));

    [Fact]
    public void TheOpenClassPanelOnTheCalendar_TakesItsSurfaceFromTheSheetTokens()
    {
        var css = Read("src", "Web", "FlowOS.Web", "Components", "Pages", "CalendarPage.razor.css");

        var rule = Regex.Match(css, @"\.fmd\.fmd-detail-open\s*>\s*\.fmd-detail\s*\{(?<body>[^}]*)\}", RegexOptions.Singleline);
        while (rule.Success && !rule.Groups["body"].Value.Contains("background", StringComparison.Ordinal))
            rule = rule.NextMatch();

        Assert.True(rule.Success, "CalendarPage.razor.css must give the open-class panel (.fmd-detail) its surface.");
        var background = Regex.Match(rule.Groups["body"].Value, @"background\s*:\s*(?<value>[^;]+);").Groups["value"].Value.Trim();
        Assert.Equal("var(--sheet-grad)", background);
    }

    [Fact]
    public void TheSheetTokens_AreDefinedInBothThemes()
    {
        var theme = Read("src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css");

        Assert.True(Regex.Matches(theme, @"--sheet-grad\s*:").Count >= 2, "--sheet-grad must be declared for the light and for the dark theme.");
        Assert.True(Regex.Matches(theme, @"--sheet-top\s*:").Count >= 2);
        Assert.True(Regex.Matches(theme, @"--sheet-bottom\s*:").Count >= 2);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}

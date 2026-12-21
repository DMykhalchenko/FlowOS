// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #10114 (D52-K6, owner 05.11): on a phone the app header is 68 px and the gap from its bottom edge to a screen's title is 12 px, so the first heading of every
/// page stands at y = 80. ONE variable carries the gap — <c>--screen-top-gap</c> — and the content area (app.css) is the only place that spends it. A page that
/// adds its own room above its title is how five pages came to stand 6 to 28 px lower than their neighbours, each by a different amount.
/// <para>
/// This guard holds three things: the variable exists with the value the decision gives it, the content area uses it for both kinds of page (a list page and any other),
/// and the pages that were corrected do not bring a top padding of their own back at phone width.
/// </para>
/// </summary>
public sealed class ScreenTopGapGuardTests
{
    private const string Variable = "--screen-top-gap";

    private static readonly string Web = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    private static string ReadUi(params string[] parts) => File.ReadAllText(Path.Combine([Web, "..", "FlowOS.Web.UI", .. parts]));

    [Fact]
    public void TheVariable_IsDefinedOnce_AsTheTwelvePixelGap()
    {
        var theme = ReadUi("wwwroot", "css", "radzen-theme.css");

        var definitions = Regex.Matches(theme, Regex.Escape(Variable) + @"\s*:\s*([^;]+);");
        Assert.Single(definitions);
        Assert.Equal("var(--space-3)", definitions[0].Groups[1].Value.Trim());
        Assert.Contains("--space-3:  12px", theme, StringComparison.Ordinal);
    }

    [Fact]
    public void TheContentArea_SpendsTheVariable_ForAListPageAndForAnyOther()
    {
        var app = ReadUi("wwwroot", "css", "app.css");

        Assert.Matches(@"\.flow-content:has\(\.flow-list-page:not\(\.flow-list-page--wide\)\)\s*\{\s*padding:\s*var\(--screen-top-gap\) 0 0;", app);
        Assert.Contains("padding-top: var(--screen-top-gap);", app, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Components/Pages/Notifications/NotificationsPage.razor.css", @"@media \(max-width: 767px\)\s*\{\s*\.mn-col\s*\{[^}]*padding-top:\s*0;")]
    [InlineData("Components/Pages/Admin/Demand/DemandPage.razor.css", @"@media \(max-width: 767px\)\s*\{\s*\.dem-shell\s*\{\s*padding:\s*0;")]
    [InlineData("Components/Pages/Settings/SettingsPage.razor.css", @"\.settings-surface\s*\{[^}]*padding-top:\s*0;")]
    [InlineData("Components/Shared/SettingsGroupList.razor.css", @"\.sgl\s*\{[^}]*padding:\s*0 var\(--space-4\);")]
    [InlineData("Components/Pages/Practitioner/TeacherStudentsPage.razor.css", @"\.ts\.flow-list-page\s*\{[^}]*padding:\s*0 16px;")]
    [InlineData("Components/Pages/Practitioner/FindHallPage.razor.css", @"@media \(max-width: 767\.98px\)\s*\{[^}]*\.fh-shell\s*\{\s*padding:\s*0;")]
    public void ACorrectedPage_AddsNoRoomAboveItsTitle_OnAPhone(string file, string pattern)
    {
        var css = File.ReadAllText(File.Exists(Path.Combine(Web, file)) ? Path.Combine(Web, file) : Path.Combine(Web, "..", "FlowOS.Web.UI", file));

        Assert.Matches(pattern, css);
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName;
        }

        throw new InvalidOperationException("Could not locate the repository root (FlowOS.sln).");
    }
}

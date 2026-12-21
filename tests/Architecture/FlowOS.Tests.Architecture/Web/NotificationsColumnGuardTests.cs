// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #10101 («Події», boards Inbox, DeskEvents; owner 11.11): the column stands at x = 16 on a phone — the content area's own gutter, the column adds no side of its own
/// (the doubled gutter of #8297 put it at 32) — and from the desktop breakpoint it stands at the LEFT, no centring, at the plate's right edge + 36 (D52-K4a) with a 30 px title.
/// A page that gives the column a side padding of its own on a phone, or lets <c>margin: 0 auto</c> centre it again on a desktop, is how this page came to differ from its boards.
/// </summary>
public sealed class NotificationsColumnGuardTests
{
    private static readonly string Web = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Web, .. parts]));

    [Fact]
    public void OnAPhone_TheColumnAddsNoSideOfItsOwn_AndTheTitleIsTwentyFour()
    {
        var css = Read("Components", "Pages", "Notifications", "NotificationsPage.razor.css");

        Assert.Matches(@"@media \(max-width: 767px\)\s*\{\s*\.mn-col\s*\{[^}]*--mn-side:\s*0px;", css);
        Assert.Matches(@"@media \(max-width: 767px\)\s*\{[^@]*\.mn-title\s*\{\s*font-size:\s*24px;", css);
    }

    // #10152 (board DeskEvents after D52-K4/K9, owner 12.11): at 1440 the head row grows to the round «Прочитати» key with its label, and the first day stands directly under it —
    // the column, the head and the days add no gap of their own (the day at y = 90 on the board and on the screen). A gap here moves every day down by that much.
    [Fact]
    public void FromTheDesktopBreakpoint_TheHeadAndTheFirstDayAddNoGapOfTheirOwn()
    {
        var css = Read("Components", "Pages", "Notifications", "NotificationsPage.razor.css");

        Assert.Matches(@"@media \(min-width: 1024px\)\s*\{[^@]*\.mn-col\s*\{[^}]*gap:\s*0;", css);
        Assert.Matches(@"@media \(min-width: 1024px\)\s*\{[^@]*\.mn-header\s*\{[^}]*margin-bottom:\s*0;", css);
    }

    [Fact]
    public void FromTheDesktopBreakpoint_TheTitleIsThirty()
    {
        var css = Read("Components", "Pages", "Notifications", "NotificationsPage.razor.css");

        Assert.Matches(@"@media \(min-width: 1024px\)\s*\{[^@]*\.mn-title\s*\{\s*font-size:\s*30px;", css);
    }

    [Fact]
    public void OnAPhone_TheFirstDayStandsFiftyThreePxUnderTheTitle_NoColumnGap_TitleLineHeightOfTheBoard()
    {
        var css = Read("Components", "Pages", "Notifications", "NotificationsPage.razor.css");

        Assert.Matches(@"@media \(max-width: 767px\)\s*\{\s*\.mn-col\s*\{[^}]*gap:\s*0;", css);
        Assert.Matches(@"@media \(max-width: 767px\)\s*\{[^@]*\.mn-title\s*\{[^}]*line-height:\s*1\.1;", css);
    }

    [Fact]
    public void WithTheRail_TheColumnStandsAtTheLeft_AtTheShellsTwentyFour()
    {
        var layout = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Layout", "MainLayout.razor.css"));

        Assert.Matches(@"\.flow-shell--rail ::deep \.mn-shell:not\(\.mn-shell--convo\) \.mn-col\s*\{[^}]*--mn-side:\s*0px;[^}]*margin-inline:\s*0 auto;", layout);
        Assert.Matches(@"\.flow-list-page:is\([^)]*\.mn-shell:not\(\.mn-shell--convo\)\)\s*\{\s*margin-inline:\s*24px;", layout);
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

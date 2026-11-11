// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #10109 (<c>/me/event/{SlotId}</c>, a booked student at 1440; board DeskBooked): the panel's content is 462 wide at x = 937 (the aside's 520 less its 28 and 1 on each side), every fact row is 58 high with 12 between
/// its label and its value, the label is 13/400, and the first line of the value is the bold one — 15/600 over a 12/400 sub-line. A shell that gives the panel back its 0 and 24 puts the content at 472 wide on x = 928.
/// </summary>
public sealed class EventDetailBookedDesktopGuardTests
{
    private static readonly string Css = File.ReadAllText(Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "EventDetail.razor.css"));

    private const string Desktop = @"@media \(min-width: 1024px\)\s*\{";

    [Fact]
    public void AtDesktop_TheBookedPanelsContentIs462Wide()
    {
        Assert.Matches(Desktop + @"[^@]*\.ev-shell:has\(\.ev-bhead, \.esv\)\s*\{\s*padding-left:\s*9px;\s*padding-right:\s*25px;", Css);
    }

    [Fact]
    public void AtDesktop_TheNotBookedStudentsPanelHasNoCrossAndNoRoomReservedForIt()
    {
        var pane = File.ReadAllText(Path.Combine(
            FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "FlowMasterDetail.razor.css"));

        Assert.Matches(Desktop + @"[^@]*\.fmd-detail:has\(\.esv\) > \.fmd-close\s*\{\s*display:\s*none;", pane);
        Assert.Matches(Desktop + @"[^@]*\.fmd-detail:has\(\.esv\) > \.fmd-detail-body\s*\{\s*padding-right:\s*0;", pane);
    }

    [Fact]
    public void AtDesktop_TheFactRowIs58High_TheLabel13_TheLeadValueBold()
    {
        Assert.Matches(Desktop + @"[^@]*\.ev-shell \.ev-bfact\s*\{\s*min-height:\s*58px;\s*gap:\s*12px;", Css);
        Assert.Matches(Desktop + @"[^@]*\.ev-shell \.ev-bfact-label\s*\{\s*font-size:\s*13px;", Css);
        Assert.Matches(Desktop + @"[^@]*\.ev-shell \.ev-bfact-value\s*\{\s*font-weight:\s*600;", Css);
        Assert.Matches(Desktop + @"[^@]*\.ev-shell \.ev-bfact-sub\s*\{\s*font-weight:\s*400;", Css);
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

// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7320 (board TabletSplit, D52-L6) — from 768 to 1023 the detail panel is 384 px with 12 px around it, and from 1024
// the desktop rule (min(520px, the rest)) stands: the tablet block must not leak above 1024 or the desktop one below 768.
public sealed class FlowMasterDetailTabletWidthCssGuardTests
{
    private static readonly Regex Tablet = new(
        @"@media\s*\(min-width:\s*768px\)\s*and\s*\(max-width:\s*1023\.98px\)\s*\{\s*\.fmd-detail\s*\{\s*flex:\s*0 0 384px;\s*margin:\s*12px 12px 12px 0;\s*\}");

    [Fact]
    public void TabletBand_HoldsThePanelAt384px_AndTheDesktopRuleIsOutsideIt()
    {
        var css = Read();
        Assert.Matches(Tablet, css);
        // The control: the desktop rule is the one that keeps min(520px …) and it sits in the plain ≥768 block, not in the tablet one.
        Assert.Matches(new Regex(@"@media\s*\(min-width:\s*768px\)\s*\{[^@]*flex:\s*0 0 min\(520px,\s*calc\(100% - 356px\)\)"), css);
        Assert.DoesNotMatch(new Regex(@"max-width:\s*1023\.98px\)\s*\{[^@]*520px"), css);
    }

    // The feed lays its own grid while a detail is open (`min(520px …)` for the panel), so the tablet band names the 384 px panel there too (a 396 px column: the panel and its 12 px margin).
    [Fact]
    public void Feed_HoldsItsPanelAt384px_OnTheTabletBand_WhileADetailIsOpen()
    {
        var css = Read("Pages", "Student", "FeedPage.razor.css");
        Assert.Matches(new Regex(@"@media\s*\(min-width:\s*768px\)\s*and\s*\(max-width:\s*1023\.98px\)\s*\{\s*\.me-shell:has\(\.fmd-detail-open\)\s*\{\s*max-width:\s*none;\s*margin-inline:\s*0;\s*grid-template-columns:\s*minmax\(0,\s*1fr\)\s*396px;"), css);
        // The control: the desktop grid keeps min(520px …) in the plain ≥768 block.
        Assert.Matches(new Regex(@"@media\s*\(min-width:\s*768px\)\s*\{\s*\.me-shell:has\(\.fmd-detail-open\)\s*\{\s*display:\s*grid;\s*grid-template-columns:\s*minmax\(0,\s*1fr\)\s*min\(520px"), css);
    }

    // The bar replaces the dock from 768 px up, not beside it (#9340): while a `.fpa` is in the page the contextual dock and its fade are not drawn,
    // and the bar itself is drawn from the same width — below it the panel is a sheet and the dock carries the keys.
    [Fact]
    public void TheDockStepsAsideForTheBar_FromTheTabletWidthUp()
    {
        var app = File.ReadAllText(System.IO.Path.Combine(Root(), "src", "Web", "FlowOS.Web", "wwwroot", "css", "app.css"));
        Assert.Matches(new Regex(@"@media\s*\(min-width:\s*768px\)\s*\{\s*body:has\(\.fpa\)\s*:is\(\.dock-wrap\.has-context,\s*\.dock-fade\)\s*\{\s*display:\s*none;"), app);

        var bar = Read("Shared", "FlowPanelActions.razor.css");
        Assert.Matches(new Regex(@"^\s*\.fpa\s*\{\s*display:\s*none;", RegexOptions.Multiline), bar);
        Assert.Matches(new Regex(@"@media\s*\(min-width:\s*768px\)\s*\{\s*\.fpa\s*\{\s*display:\s*block;"), bar);
        // The control: no upper bound is left on the bar, so the 1440 px panel draws it too.
        Assert.DoesNotMatch(new Regex(@"max-width:\s*1023\.98px\)\s*\{\s*\.fpa\s*\{"), bar);
    }

    private static string Root()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        return dir!;
    }

    private static string Read() => Read("Shared", "FlowMasterDetail.razor.css");

    private static string Read(params string[] under)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        var text = File.ReadAllText(Path.Combine([dir!, "src", "Web", "FlowOS.Web", "Components", .. under]));
        return Regex.Replace(text, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}

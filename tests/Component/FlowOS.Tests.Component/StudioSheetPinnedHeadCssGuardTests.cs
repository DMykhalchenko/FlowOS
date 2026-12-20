// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #9929 (D52-H2) — the handle, the title and the space line of every phone sheet over /s/{Slug} stay while the list scrolls. bUnit has no layout
// engine, so this asserts the committed CSS and the markup: the head is sticky on every sheet, draws the sheet's gradient over the sheet's height
// (so no tone shows at its edges), and carries a line that appears on scroll; every sheet's top comes from one custom property the head reads.
public sealed class StudioSheetPinnedHeadCssGuardTests
{
    [Fact]
    public void TheHead_IsStickyOnEverySheet_AndBleedsOverTheSheetPadding()
    {
        var css = Css();

        Assert.Matches(new Regex(@"\n\.shs-head\s*\{[^}]*position:\s*sticky;[^}]*top:\s*-10px;[^}]*margin:\s*-10px -20px 0;[^}]*padding:\s*10px 20px 12px"), css);
        Assert.DoesNotContain("display: contents", css);
        Assert.DoesNotContain("shs-head--pinned", css);
    }

    [Fact]
    public void TheHead_DrawsTheSheetGradientOverTheSheetHeight_AndEverySheetSetsItsTopOnce()
    {
        var css = Css();

        Assert.Matches(new Regex(@"\.shs-head\s*\{[^}]*var\(--sheet-grad\) 0 0 / 100% calc\(100vh - var\(--shs-top\)\) no-repeat"), css);
        Assert.Matches(new Regex(@"\.shs\s*\{\s*--shs-top:\s*200px;\s*position:\s*fixed;\s*inset:\s*var\(--shs-top\) 0 0"), css);
        Assert.Matches(new Regex(@"\.shs--short\s*\{\s*--shs-top:\s*270px"), css);
        Assert.Matches(new Regex(@"\.shs--low\s*\{\s*--shs-top:\s*360px"), css);
        Assert.Matches(new Regex(@"\.shs--tall\s*\{\s*--shs-top:\s*40px"), css);
    }

    [Fact]
    public void AThinLine_AppearsUnderTheHead_WhileTheListScrolls()
    {
        var css = Css();

        Assert.Matches(new Regex(@"\.shs-head::after\s*\{[^}]*height:\s*1px;[^}]*background:\s*var\(--line\);[^}]*opacity:\s*0"), css);
        Assert.Matches(new Regex(@"animation-timeline:\s*scroll\(nearest block\)"), css);
    }

    [Fact]
    public void TheCenteredCard_KeepsAFlatFace_BecauseItsHeightFollowsItsContent()
    {
        var css = Css();

        Assert.Matches(new Regex(@"\.shs--center \.shs-head\s*\{[^}]*margin:\s*-18px -28px 0;[^}]*padding:\s*18px 28px 12px;[^}]*background:\s*var\(--sticky-face, var\(--sheet-top\)\)"), css);
    }

    private static string Css()
    {
        var current = AppContext.BaseDirectory;
        while (current is not null && !File.Exists(Path.Combine(current, "FlowOS.sln")))
            current = Path.GetDirectoryName(current);

        Assert.NotNull(current);
        return File.ReadAllText(WebSources.Resolve(Path.Combine(current, "src", "Web", "FlowOS.Web", "Components", "Pages", "Public", "StudioSheetFrame.razor.css"))).ReplaceLineEndings("\n");
    }
}

// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #8457 — the phone sheets over /s/{Slug} (StudioSheetFrame) are CSS-only on a flowing page whose html/body are
// unlocked (LandingLayout). In an in-app browser (Instagram) a drag in the sheet scrolled the page behind it.
public sealed class StudioSheetScrollContainmentCssGuardTests
{
    [Fact]
    public void Sheet_ContainsItsOverscroll_AndScrimTakesNoTouchScroll()
    {
        var css = Read("Components", "Pages", "Public", "StudioSheetFrame.razor.css");
        Assert.Matches(new Regex(@"\.shs\s*\{[^}]*overscroll-behavior:\s*contain"), css);
        Assert.Matches(new Regex(@"\.shs-scrim\s*\{[^}]*touch-action:\s*none"), css);
    }

    // #14074 — with the keyboard up a page is some 380 px high: a sheet that starts 270 px down shows its pinned head and not the field. The rule stands after the modifiers, which weigh the same.
    [Fact]
    public void Sheet_RisesOnALowPage_SoTheFieldIsSeenOverTheKeyboard()
    {
        var css = Read("Components", "Pages", "Public", "StudioSheetFrame.razor.css");
        var low = Regex.Match(css, @"\(max-height:\s*500px\)\s*\{\s*\.shs\s*\{\s*--shs-top:\s*40px");
        Assert.True(low.Success);
        Assert.True(low.Index > css.LastIndexOf(".shs--tall {", StringComparison.Ordinal));
    }

    [Fact]
    public void DocumentScroll_IsLockedOnPhone_WhileASheetIsUp()
    {
        var css = Read("..", "FlowOS.Web.UI", "wwwroot", "css", "app.css");
        Assert.Matches(new Regex(@"@media\s*\(max-width:\s*47\.99rem\)\s*\{\s*html:has\(body \.shs-layer\[data-open=""true""\]\),\s*body:has\(\.shs-layer\[data-open=""true""\]\)\s*\{[^}]*overflow:\s*hidden"), css);
        // #8471 — the sheets are always in the page, so the lock must follow the OPEN one, not the presence of a scrim.
        Assert.DoesNotMatch(new Regex(@"has\((body )?\.shs-scrim\)"), css);
    }

    // #8471 — a sheet slides in and out (--dur-sheet and --ease-out, as every other sheet), the closed layer is hidden only after the slide,
    // and reduced motion turns the slide off.
    [Fact]
    public void Sheet_SlidesInAndOut_AndReducedMotionTurnsItOff()
    {
        var css = Read("Components", "Pages", "Public", "StudioSheetFrame.razor.css");
        Assert.Matches(new Regex(@"\.shs\s*\{[^}]*transform:\s*translateY\(100%\)[^}]*transition:\s*transform\s+var\(--dur-sheet\)"), css);
        Assert.Matches(new Regex(@"\.shs-layer\[data-open=""true""\]\s+\.shs\s*\{[^}]*transform:\s*none"), css);
        Assert.Matches(new Regex(@"\.shs-layer\s*\{[^}]*visibility:\s*hidden[^}]*transition:\s*visibility\s+var\(--dur-sheet\)"), css);
        Assert.Matches(new Regex(@"prefers-reduced-motion:\s*reduce\)\s*\{[^}]*\.shs\b[^}]*transition:\s*none"), css);
    }

    [Fact]
    public void StudioSheetsScript_IsLoadedGlobally_AndOwnsTheSheetControls()
    {
        Assert.Contains("js/studio-sheets.js", Read("Components", "App.razor"));
        var js = Read("wwwroot", "js", "studio-sheets.js");
        Assert.Contains("popstate", js);
        Assert.Contains("touchend", js);
        Assert.Contains("Escape", js);
    }

    // #9203 — in Instagram's in-app browser a downward drag that starts at the top of a sheet is taken by the page behind and ends in
    // touchcancel, so the swipe closes on the move; the page behind never gets a drag the sheet cannot use.
    [Fact]
    public void SwipeDown_ClosesOnTheMove_AndTheSheetDoesNotChainItsScrollToThePage()
    {
        var js = Read("wwwroot", "js", "studio-sheets.js");
        var move = js[js.IndexOf("addEventListener('touchmove'", StringComparison.Ordinal)..];
        Assert.Matches(new Regex(@"addEventListener\('touchmove',[\s\S]*?\{\s*passive:\s*false\s*\}\)"), js);
        Assert.Matches(new Regex(@"dy\s*>=\s*CLOSE_SWIPE[^}]*close\(\)"), move);
        Assert.Contains("e.preventDefault()", move);
        Assert.DoesNotMatch(new Regex(@"addEventListener\('touchend',\s*function\s*\(e\)\s*\{[^}]*close\(\)"), js);
    }

    private static string Read(params string[] parts)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        var text = File.ReadAllText(WebSources.Resolve(Path.Combine([dir!, "src", "Web", "FlowOS.Web", .. parts])));
        return Regex.Replace(text, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
    }
}

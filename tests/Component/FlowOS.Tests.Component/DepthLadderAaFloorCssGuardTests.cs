using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #3572 — the feed depth ladder faded real text below AA: at the shipped .50 floor a row title composited
// to 2.85:1, and 87 of 134 text elements on one page were under 4.5:1. Product ruled "raise the floor"
// (option B), so the ladder now bottoms out at .68.
//
// This guard does NOT assert the literal .68. It recomputes the floor the canon says the number came from —
// the lowest alpha at which --sumi still clears AA against --paper, read from the shipped tokens in BOTH
// themes — and asserts every rung of every depth ladder sits at or above it. Hardcoding .68 would pass
// forever after a token change that moved the requirement, which is exactly how #3571's inks drifted under
// AA in the first place: the ladder is only correct RELATIVE to the ink it fades.
//
// #3576 — it now covers the CALENDAR's fcal-depth too, and the file was renamed off "Feed" because that
// name was the hole. The ruling was a law about depth ladders, but the guard was written against the two
// ladders that had been measured, and the calendar's floor sat at .28 — LOWER than the .50 that started
// all this — for as long as this file was green. A guard named after one surface stops anyone asking
// which other surfaces the rule reaches.
public sealed class DepthLadderAaFloorCssGuardTests
{
    // The rungs are authored to two decimals, so a rung may sit a hair under a recomputed irrational
    // requirement without being a real regression. Anything more is the ladder genuinely below its floor.
    private const double RoundingSlack = 0.005;

    [Fact]
    public void RequiredFloor_IsDerivedFromTheShippedTokens_NotAssumed()
    {
        var floor = RequiredFloor();
        // A sanity band, not a restatement of the value: if this ever leaves it, the tokens moved enough
        // that the ladder needs a deliberate retune rather than a silently-passing test.
        Assert.InRange(floor, 0.4, 0.95);
        // The control the whole file rests on: the requirement must actually bite. --sumi at the floor
        // clears AA and at a visibly lower alpha does not — otherwise every assertion below passes for
        // the wrong reason (a parser that found nothing measures nothing).
        var (ink, paper) = LightPair();
        Assert.True(Contrast(Over(ink, paper, floor), paper) >= 4.5);
        Assert.False(Contrast(Over(ink, paper, floor - 0.1), paper) >= 4.5);
    }

    [Fact]
    public void FdDepthKeyframes_NeverDimARowBelowTheAaFloor()
    {
        var floor = RequiredFloor();
        var css = ReadCss("Components", "Pages", "Student", "FeedPage.razor.css");
        var frames = Regex.Match(css, @"@keyframes\s+fd-depth\s*\{(?<b>.*?)\n\}", RegexOptions.Singleline);
        Assert.True(frames.Success, "@keyframes fd-depth not found — the feed's depth ladder moved or was renamed.");

        var rungs = Opacities(frames.Groups["b"].Value);
        Assert.NotEmpty(rungs);
        // The ladder must survive the fix in BOTH directions, because a floor check alone is satisfied by
        // deleting the ladder. Flatten-DOWN (every rung at the floor) loses the «зараз» focus; flatten-UP
        // (every rung at 1) is the one a future AA fix would actually reach for — it clears every contrast
        // assertion in this file while removing the depth cue canon §6 requires. So: something reaches
        // full opacity, and something still recedes.
        Assert.Contains(rungs, o => o >= 1.0);
        Assert.True(rungs.Min() <= 0.90,
            "every fd-depth rung is ≥ .90 — the ladder no longer recedes, and canon §6 makes the «зараз» focus a law of the row list, not an optional decoration.");
        foreach (var o in rungs)
            Assert.True(o >= floor - RoundingSlack,
                $"fd-depth rung {o} is below the AA floor {floor:F3} — a row's opacity composites its text (#3572).");
    }

    [Theory]
    // Both static branches hold fd-depth's outermost marks by hand, so they inherit the same law. The
    // reduced-motion one matters most: it is where a motion-sensitive reader lands, and they cannot
    // scroll a row to the scrollport centre to read it.
    [InlineData(@"@supports not \(animation-timeline: view\(\)\)")]
    [InlineData(@"@media \(prefers-reduced-motion: reduce\)")]
    public void StaticFallbacks_HoldTheSameFloor_AsTheAnimatedLadder(string atRulePattern)
    {
        var floor = RequiredFloor();
        var css = ReadCss("Components", "Pages", "Student", "FeedPage.razor.css");
        // EVERY matching block and EVERY row rule inside it, not just the first of each: a guard that
        // stops at the first match is silently blind to a second reduced-motion block, or to a later
        // .fd-item override further down the file — which is precisely how a floor gets undone.
        var blocks = Regex.Matches(css, atRulePattern + @"\s*\{(?<b>.*?)\n\}", RegexOptions.Singleline);
        Assert.NotEmpty(blocks);

        var rungs = new List<double>();
        foreach (Match block in blocks)
        {
            // The ROW's opacity only (.fd-item {…}) — .fd-item::after is the hairline, which composites
            // no text and is deliberately free to sit lower.
            var rows = Regex.Matches(block.Groups["b"].Value, @"\.fd-item\s*\{(?<d>[^}]*)\}");
            Assert.True(rows.Count > 0, "no .fd-item row rule in the fallback block — every row would keep the animated ladder's fill value.");
            rungs.AddRange(rows.SelectMany(m => Opacities(m.Groups["d"].Value)));
        }

        Assert.NotEmpty(rungs);
        foreach (var o in rungs)
            Assert.True(o >= floor - RoundingSlack,
                $"fallback .fd-item opacity {o} is below the AA floor {floor:F3} (#3572).");
    }

    // #3576 — the calendar's own ladder, driving the week list (.fcal-week-item). Until #6495 the same
    // keyframe set also drove the day-panel rows (.fcal-panel-item); that ladder was retired when the
    // Month day-panel moved to CalendarDayRow, a bounded single-day list with no «зараз» focus. Same
    // both-directions shape as fd-depth: a floor check alone is satisfied by deleting the ladder.
    [Fact]
    public void FcalDepthKeyframes_NeverDimARowBelowTheAaFloor()
    {
        var floor = RequiredFloor();
        var css = ReadCss("Components", "Shared", "FlowCalendar.razor.css");
        var frames = Regex.Match(css, @"@keyframes\s+fcal-depth\s*\{(?<b>.*?)\n\}", RegexOptions.Singleline);
        Assert.True(frames.Success, "@keyframes fcal-depth not found — the calendar's depth ladder moved or was renamed.");

        var rungs = Opacities(frames.Groups["b"].Value);
        Assert.NotEmpty(rungs);
        Assert.Contains(rungs, o => o >= 1.0);
        Assert.True(rungs.Min() <= 0.90,
            "every fcal-depth rung is ≥ .90 — the ladder no longer recedes, and canon §6 makes the «зараз» focus a law of the row list, not an optional decoration.");
        foreach (var o in rungs)
            Assert.True(o >= floor - RoundingSlack,
                $"fcal-depth rung {o} is below the AA floor {floor:F3} — a row's opacity composites its text (#3576).");
    }

    [Theory]
    // The calendar's static branches hold the week list's outermost mark by hand — the day-panel rules
    // these blocks used to also carry were removed entirely with the ladder itself (#6495; CalendarDayRow
    // has no depth ladder to fall back from). The reduced-motion branch is where this bit hardest: the
    // reader has asked not to be moved, so they cannot scroll a row to the centre to read it, and .5 was
    // the permanent floor they were left on.
    [InlineData(@"@supports not \(animation-timeline: view\(\)\)")]
    [InlineData(@"@media \(prefers-reduced-motion: reduce\)")]
    public void CalendarStaticFallbacks_HoldTheSameFloor_AsTheAnimatedLadder(string atRulePattern)
    {
        var floor = RequiredFloor();
        var css = ReadCss("Components", "Shared", "FlowCalendar.razor.css");
        var blocks = Regex.Matches(css, atRulePattern + @"\s*\{(?<b>.*?)\n\}", RegexOptions.Singleline);
        Assert.NotEmpty(blocks);

        var rungs = new List<double>();
        var rowRules = 0;
        foreach (Match block in blocks)
        {
            // The ROW rules only — `.fcal-week-item {…}` / `.fcal-panel-item {…}`. Their ::after is the
            // hairline, which composites no text and is deliberately free to sit lower; the
            // [data-fcal-week-now] focus rule is a row rule too and must clear the floor like any other.
            var rows = Regex.Matches(block.Groups["b"].Value, @"\.fcal-(?:week|panel)-item(?:\[[^\]]*\])?\s*\{(?<d>[^}]*)\}");
            rowRules += rows.Count;
            rungs.AddRange(rows.SelectMany(m => Opacities(m.Groups["d"].Value)));
        }

        Assert.True(rowRules > 0, "no .fcal-*-item row rule in the fallback blocks — every row would keep the animated ladder's fill value.");
        Assert.NotEmpty(rungs);
        foreach (var o in rungs)
            Assert.True(o >= floor - RoundingSlack,
                $"fallback .fcal-*-item opacity {o} is below the AA floor {floor:F3} (#3576).");
    }

    [Fact]
    public void FcDepthRungs_NeverDimACardBelowTheAaFloor()
    {
        var floor = RequiredFloor();
        var css = ReadCss("Components", "Shared", "FlowCard.razor.css");
        // No caller sets Depth today (every non-belt card renders fc-depth-0), so these rungs are currently
        // unreachable — which is precisely why they need a guard: nothing on screen would reveal a rung put
        // back under the floor, and the canon table would quietly disagree with the CSS again.
        var rungs = Regex.Matches(css, @"\.fc-depth-[1-4]\s*\{(?<d>[^}]*)\}")
            .SelectMany(m => Opacities(m.Groups["d"].Value))
            .ToList();
        Assert.Equal(4, rungs.Count);
        foreach (var o in rungs)
            Assert.True(o >= floor - RoundingSlack,
                $".fc-depth rung {o} is below the AA floor {floor:F3} (#3572).");
    }

    // ── the derivation ──────────────────────────────────────────────────────────────────────────────

    // The lowest alpha at which --sumi still clears 4.5:1, taken as the strictest case across both themes
    // AND every paper surface a row can sit on. Which theme binds is a property of the tokens, not a
    // constant (light does today, ~.674 vs ~.513) — and so is which paper binds: --paper is the strictest
    // now (--paper-1/-2 want .662/.652 light), but a future paper tone could invert that and a guard that
    // silently assumed --paper would keep passing. Assume neither; compute both.
    private static readonly string[] PaperSurfaces = ["paper", "paper-1", "paper-2"];

    private static double RequiredFloor()
    {
        var light = ThemeBlock(LightSelector);
        var dark = ThemeBlock(DarkSelector);
        return PaperSurfaces
            .SelectMany(p => new[]
            {
                MinAlpha(Hex(Token(light, "sumi")), Hex(Token(light, p))),
                MinAlpha(Hex(Token(dark, "sumi")), Hex(Token(dark, p))),
            })
            .Max();
    }

    private static double MinAlpha((double R, double G, double B) ink, (double R, double G, double B) paper)
    {
        for (var i = 1; i <= 1000; i++)
        {
            var a = i / 1000.0;
            if (Contrast(Over(ink, paper, a), paper) >= 4.5) return a;
        }
        Assert.Fail("--sumi never clears AA on --paper at any opacity — the ink tokens are broken, not the ladder.");
        return 1;
    }

    private static (double R, double G, double B) Over(
        (double R, double G, double B) fg, (double R, double G, double B) bg, double a) =>
        (fg.R * a + bg.R * (1 - a), fg.G * a + bg.G * (1 - a), fg.B * a + bg.B * (1 - a));

    private static double Contrast((double R, double G, double B) a, (double R, double G, double B) b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        var (hi, lo) = la > lb ? (la, lb) : (lb, la);
        return (hi + 0.05) / (lo + 0.05);
    }

    private static double Luminance((double R, double G, double B) c)
    {
        static double Ch(double v)
        {
            v /= 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
    }

    private const string LightSelector = @":root,\s*\r?\n\[data-theme=""light""\]";
    private const string DarkSelector = @"\[data-theme=""dark""\]";

    private static ((double R, double G, double B) Ink, (double R, double G, double B) Paper) LightPair()
    {
        var block = ThemeBlock(LightSelector);
        return (Hex(Token(block, "sumi")), Hex(Token(block, "paper")));
    }

    private static string ThemeBlock(string selectorPattern)
    {
        var css = ReadCss("wwwroot", "css", "radzen-theme.css");
        var m = Regex.Match(css, selectorPattern + @"\s*\{(?<b>.*?)\n\}", RegexOptions.Singleline);
        Assert.True(m.Success, $"theme block '{selectorPattern}' not found in radzen-theme.css");
        return m.Groups["b"].Value;
    }

    private static string Token(string block, string name)
    {
        var m = Regex.Match(block, @"--" + name + @":\s*(?<v>#[0-9a-fA-F]{6})\s*;");
        Assert.True(m.Success, $"token --{name} not found (or is no longer a plain 6-digit hex)");
        return m.Groups["v"].Value;
    }

    private static (double R, double G, double B) Hex(string hex) =>
        (int.Parse(hex.Substring(1, 2), NumberStyles.HexNumber),
         int.Parse(hex.Substring(3, 2), NumberStyles.HexNumber),
         int.Parse(hex.Substring(5, 2), NumberStyles.HexNumber));

    private static List<double> Opacities(string cssFragment) =>
        Regex.Matches(cssFragment, @"(?<![\w-])opacity:\s*(?<v>[\d.]+)")
            .Select(m => double.Parse(m.Groups["v"].Value, CultureInfo.InvariantCulture))
            .ToList();

    private static string ReadCss(params string[] relative) =>
        StripComments(File.ReadAllText(Path.Combine(
            new[] { RepoRoot(), "src", "Web", "FlowOS.Web" }.Concat(relative).ToArray())));

    private static string StripComments(string css) =>
        Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return dir!;
    }
}

// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7320 (D13-A1) — one breakpoint scale 600 / 768 / 1024 (and 1366, the one step the detail panel's width adds: 384 px below it, 520 px from it — owner 2026-11-05, #9556). A width condition of a media query (or of a matchMedia call
// in a script) is either on the scale or on the phone list below, which names the reason of every value under 600 px
// that survives (page-canon.md → the breakpoint scale). Anything else splits the layout from its neighbours at a width
// the boards never drew: 640 → 600, 880 → 768, 720 → 768, 760 → 767, 900 and 1100 → 1024 already moved.
public sealed class BreakpointScaleCssGuardTests
{
    // The scale and its complements (max-width is the width one pixel below a min-width; the fractional forms are the
    // same lines written so that a fractional viewport does not fall between two queries).
    private static readonly HashSet<double> Scale = [600, 599, 599.98, 768, 767, 767.98, 1024, 1023, 1023.98, 1366, 1365, 1365.98];

    // Phone values — below the 600 px dialog line, so they only ever act on a phone. Each one stays because it styles a
    // detail the scale cannot (a title that wraps, a row that no longer fits), not because it is a layout switch.
    private static readonly Dictionary<double, string> Phone = new()
    {
        [375] = "the narrowest phones: a content title and a block bar that no longer fit on one line",
        [380] = "the narrowest phones: the landing header's sign-in label",
        [389.98] = "narrower than the boards' phone: the app's two legal links no longer fit side by side",
        [400] = "narrow phones: the feed header drops its top padding",
        [420] = "a phone wide enough for two keys in a row (the profile plate, the studio's social keys)",
        [480] = "phone shells: the page padding of single-column forms and lists",
        [540] = "a wide phone: the content gallery goes from one column to two",
        [560] = "a wide phone: the field range, the search row, the action row and the settings avatar mark",
    };

    private static readonly Regex WidthCondition = new(
        @"(?:min-width|max-width)\s*:\s*(?<n>\d+(?:\.\d+)?)px|width\s*[<>]=?\s*(?<n>\d+(?:\.\d+)?)px",
        RegexOptions.Compiled);

    [Fact]
    public void Stylesheets_UseOnlyTheScaleOrAListedPhoneValue()
    {
        Assert.True(WebFiles("*.css").Count() > 50, "the scan found no stylesheets — a guard that reads nothing passes");
        var offenders = new List<string>();
        foreach (var file in WebFiles("*.css"))
            offenders.AddRange(OffScaleMediaQueries(StripComments(File.ReadAllText(file))).Select(q => $"{Relative(file)}: {q}"));

        Assert.True(offenders.Count == 0, "Width off the scale (use 600 / 768 / 1024, or list a phone value with its reason):\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void Scripts_AskMatchMediaOnlyForTheScaleOrAListedPhoneValue()
    {
        Assert.True(WebFiles("*.js").Any(), "the scan found no scripts — a guard that reads nothing passes");
        var offenders = new List<string>();
        foreach (var file in WebFiles("*.js"))
            foreach (Match call in Regex.Matches(File.ReadAllText(file), @"matchMedia\(\s*['""`][^'""`]*['""`]"))
                if (OffScaleMediaQueries("@media " + call.Value + " {").Any())
                    offenders.Add($"{Relative(file)}: {call.Value}");

        Assert.True(offenders.Count == 0, "Width off the scale in a script (use 600 / 768 / 1024):\n" + string.Join('\n', offenders));
    }

    // A value on the phone list that no stylesheet uses any more is a stale reason: the list must not outlive its users.
    [Fact]
    public void EveryListedPhoneValue_IsStillUsedSomewhere()
    {
        var used = new HashSet<double>();
        foreach (var file in WebFiles("*.css"))
            foreach (Match media in Regex.Matches(StripComments(File.ReadAllText(file)), @"@media[^{]*"))
                foreach (Match cond in WidthCondition.Matches(media.Value))
                    used.Add(Value(cond));

        var stale = Phone.Keys.Where(v => !used.Contains(v)).ToList();
        Assert.True(stale.Count == 0, "Phone values on the list that no stylesheet uses: " + string.Join(", ", stale));
    }

    // The guard must be able to say no: the scanner finds a value off the scale in a sample it is handed — and lets the
    // scale and a listed phone value through.
    [Theory]
    [InlineData("@media (min-width: 880px) { a { b: c } }")]
    [InlineData("@media (max-width:639px) { a { b: c } }")]
    [InlineData("@media (width <= 640px) { a { b: c } }")]
    [InlineData("@media (min-width: 720px) { a { b: c } }")]
    [InlineData("@media (min-width: 900px) { a { b: c } }")]
    [InlineData("@media (min-width: 1100px) { a { b: c } }")]
    [InlineData("@media (min-width: 1280px) { a { b: c } }")]
    [InlineData("@media (max-width: 500px) { a { b: c } }")]
    public void Scanner_FlagsAValueOffTheScale(string css)
    {
        Assert.Single(OffScaleMediaQueries(css));
    }

    [Theory]
    [InlineData("@media (min-width: 768px) { a { b: c } }")]
    [InlineData("@media (max-width: 767.98px) { a { b: c } }")]
    [InlineData("@media (width >= 1024px) { a { b: c } }")]
    [InlineData("@media (max-width: 480px) { a { b: c } }")]
    [InlineData("@media (max-width: 1365.98px) { a { b: c } }")]
    public void Scanner_LetsTheScaleAndAListedPhoneValueThrough(string css)
    {
        Assert.Empty(OffScaleMediaQueries(css));
    }

    private static double Value(Match cond) => double.Parse(cond.Groups["n"].Value, CultureInfo.InvariantCulture);

    private static IEnumerable<string> OffScaleMediaQueries(string css) =>
        Regex.Matches(css, @"@media[^{]*")
            .Where(m => WidthCondition.Matches(m.Value).Any(c => !Scale.Contains(Value(c)) && !Phone.ContainsKey(Value(c))))
            .Select(m => m.Value.Trim());

    private static string StripComments(string text) => Regex.Replace(text, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

    private static string WebRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        return Path.Combine(dir!, "src", "Web", "FlowOS.Web");
    }

    private static string Relative(string file) => WebSources.Relative(WebRoot(), file).Replace('\\', '/');

    private static IEnumerable<string> WebFiles(string pattern) =>
        WebSources.Enumerate(WebRoot(), pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}lib{Path.DirectorySeparatorChar}"));
}

// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7320 (D13-A1) — one breakpoint scale 600 / 768 / 1024. The dialog line moved 640 → 600 and the list + detail line
// 880 → 768; a media query (or a matchMedia call in a script) that still names a retired value splits the layout from
// its neighbours at a width the boards never drew. Other values (480, 560, 720, 900 …) are not governed here.
public sealed class BreakpointScaleCssGuardTests
{
    private static readonly int[] Retired = [640, 639, 880, 879];

    private static readonly Regex WidthCondition = new(
        @"(?:min-width|max-width)\s*:\s*(?<n>\d+(?:\.\d+)?)px|width\s*[<>]=?\s*(?<n>\d+(?:\.\d+)?)px",
        RegexOptions.Compiled);

    [Fact]
    public void Stylesheets_DoNotUseARetiredBreakpoint()
    {
        Assert.True(WebFiles("*.css").Count() > 50, "the scan found no stylesheets — a guard that reads nothing passes");
        var offenders = new List<string>();
        foreach (var file in WebFiles("*.css"))
        {
            offenders.AddRange(RetiredMediaQueries(StripComments(File.ReadAllText(file))).Select(q => $"{Relative(file)}: {q}"));
        }

        Assert.True(offenders.Count == 0, "Retired breakpoint (use 600 / 768 / 1024):\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void Scripts_DoNotAskMatchMediaForARetiredBreakpoint()
    {
        Assert.True(WebFiles("*.js").Any(), "the scan found no scripts — a guard that reads nothing passes");
        var offenders = new List<string>();
        foreach (var file in WebFiles("*.js"))
            foreach (Match call in Regex.Matches(File.ReadAllText(file), @"matchMedia\(\s*['""`][^'""`]*['""`]"))
                foreach (Match cond in WidthCondition.Matches(call.Value))
                    if (Retired.Contains((int)double.Parse(cond.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture)))
                        offenders.Add($"{Relative(file)}: {call.Value}");

        Assert.True(offenders.Count == 0, "Retired breakpoint in a script (use 600 / 768 / 1024):\n" + string.Join('\n', offenders));
    }

    // The guard must be able to say no: the scanner finds a retired value in a sample it is handed.
    [Theory]
    [InlineData("@media (min-width: 880px) { a { b: c } }")]
    [InlineData("@media (max-width:639px) { a { b: c } }")]
    [InlineData("@media (width <= 640px) { a { b: c } }")]
    public void Scanner_FlagsARetiredValue(string css)
    {
        Assert.Single(RetiredMediaQueries(css));
    }

    private static IEnumerable<string> RetiredMediaQueries(string css) =>
        Regex.Matches(css, @"@media[^{]*")
            .Where(m => WidthCondition.Matches(m.Value).Any(c => Retired.Contains((int)double.Parse(c.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture))))
            .Select(m => m.Value.Trim());

    private static string StripComments(string text) => Regex.Replace(text, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

    private static string WebRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        return Path.Combine(dir!, "src", "Web", "FlowOS.Web");
    }

    private static string Relative(string file) => Path.GetRelativePath(WebRoot(), file).Replace('\\', '/');

    private static IEnumerable<string> WebFiles(string pattern) =>
        Directory.EnumerateFiles(WebRoot(), pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}lib{Path.DirectorySeparatorChar}"));
}

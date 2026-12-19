using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Architecture.Web;

// D41-V1…V7, DEC-335 (#7618) — the motion tokens are the one place a curve or a duration is decided, so the canon's two
// rules are held on the tokens themselves: no spring and no overshoot (a control point outside 0…1), and nothing longer
// than 300 ms except the 1.2 s fade of a new row's tint. DesignRuleRatchetGuardTests keeps `cubic-bezier(` out of every
// other declaration; this guard keeps what the tokens say honest.
public sealed class MotionTokenGuardTests
{
    private const string CssPath = "src/Web/FlowOS.Web.UI/wwwroot/css/radzen-theme.css";

    private static readonly Regex Ease = new(
        @"(--ease-(?:out|in|std))\s*:\s*cubic-bezier\(\s*([-\d.]+)\s*,\s*([-\d.]+)\s*,\s*([-\d.]+)\s*,\s*([-\d.]+)\s*\)\s*;",
        RegexOptions.Compiled);

    private static readonly Regex Duration = new(@"(--dur-[a-z]+)\s*:\s*(\d+)ms\s*;", RegexOptions.Compiled);

    [Fact]
    public void TheThreeEaseTokensAreDeclared()
    {
        var names = Ease.Matches(Css()).Select(m => m.Groups[1].Value).Distinct().Order().ToArray();

        Assert.Equal(["--ease-in", "--ease-out", "--ease-std"], names);
    }

    [Fact]
    public void NoEaseTokenOvershoots()
    {
        foreach (Match m in Ease.Matches(Css()))
        {
            for (var g = 2; g <= 5; g++)
            {
                var v = double.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture);
                Assert.True(v is >= 0 and <= 1, $"{m.Groups[1].Value} has a control value {v} outside 0…1 — a spring is not in the canon (D41-V1).");
            }
        }
    }

    [Fact]
    public void NoDurationIsLongerThan300ms_ExceptTheTintFade()
    {
        var found = Duration.Matches(Css()).ToArray();
        Assert.NotEmpty(found);

        foreach (var m in found.Where(m => m.Groups[1].Value != "--dur-tint"))
            Assert.True(int.Parse(m.Groups[2].Value) <= 300, $"{m.Groups[1].Value} is {m.Groups[2].Value} ms; transitions are at most 300 ms (D41-V1).");
    }

    private static string Css()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, CssPath.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
                return File.ReadAllText(candidate);
            dir = dir.Parent;
        }

        throw new InvalidOperationException($"could not locate {CssPath} above {AppContext.BaseDirectory}");
    }
}

using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #9031 — «Зали» inside «Розклад» used to centre `.sh` with `margin: 0 auto` and cap it at 560 px inside the page shell, which is a flex column. An auto margin
// on a flex item switches `stretch` off, so the block shrank to its content (283 px at 390 and at 1440). The owner's ruling: the body fills the feed column like
// «Заняття», no cap, no centring. bunit does not lay anything out, so the rule is pinned by shape; the measured widths are in the PR.
public sealed class SpaceHallsViewStyleGuardTests
{
    private static string Css => File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "SpaceHallsView.razor.css"));

    [Fact]
    public void TheBody_FillsTheFeedColumn_WithNoCapAndNoCentring()
    {
        var rule = Regex.Replace(Regex.Match(Css, @"^\.sh \{(?<body>.*?)^\}", RegexOptions.Multiline | RegexOptions.Singleline).Groups["body"].Value, @"/\*.*?\*/", "", RegexOptions.Singleline);

        Assert.Matches(new Regex(@"\bwidth: 100%"), rule);
        Assert.Matches(new Regex(@"box-sizing: border-box"), rule);
        Assert.DoesNotContain("margin: 0 auto", rule);
        Assert.DoesNotContain("max-width", rule);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}

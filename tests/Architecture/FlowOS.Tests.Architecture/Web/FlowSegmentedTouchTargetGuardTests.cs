using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #7000 — FlowSegmented's DEFAULT item had no min-height and rendered ~30px, under the 44px touch target, on all
// 19 of its uses; only .seg-filled .seg-item carried the floor. SystemPageTouchTargetGuardTests checks a list of
// auth/error pages and never looked at this component, so nothing noticed. This pins the floor on the BASE rule,
// where it covers every variant instead of relying on each caller to override it.
public sealed partial class FlowSegmentedTouchTargetGuardTests
{
    private static readonly string Css = File.ReadAllText(Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowSegmented.razor.css"));

    // The base rule only: a line that starts with `.seg-item {` (not `.seg-filled .seg-item {`, not a pseudo or
    // descendant selector).
    [GeneratedRegex(@"^\.seg-item\s*\{(?<body>[^}]*)\}", RegexOptions.Multiline)]
    private static partial Regex BaseItemRule();

    [Fact]
    public void TheBaseItemRule_ExistsAndIsFound()
    {
        // The instrument can say no: if the regex matched nothing, the next test would pass for the wrong reason.
        Assert.True(BaseItemRule().IsMatch(Css), "the base `.seg-item { … }` rule was not found in FlowSegmented.razor.css");
    }

    [Fact]
    public void EveryItem_MeetsTheTouchTarget_ThroughTheBaseRule()
    {
        var body = BaseItemRule().Match(Css).Groups["body"].Value;

        Assert.Contains("min-height: 44px", body);
    }

    [Fact]
    public void TheFilledVariant_KeepsItsOwnFloor()
    {
        Assert.Matches(@"\.seg-filled\s+\.seg-item\s*\{[^}]*min-height:\s*44px", Css);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}

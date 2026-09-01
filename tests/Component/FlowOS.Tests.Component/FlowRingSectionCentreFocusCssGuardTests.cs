// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #4837 — the §6a-group centre cell became a real <button> in #4800 so it can re-descend, and its
// :focus-visible shipped a plain outline/border-radius box — the exact frame §0.2/§3/§6a exist to
// forbid, and the one the ring's own root :focus-visible clause (a couple hundred lines up in the same
// file) already answers a different way. This guard reads the CSS source so the box cannot come back
// and the line-based replacement cannot be silently dropped.
public sealed class FlowRingSectionCentreFocusCssGuardTests
{
    [Fact]
    public void SectionCentreFocus_NeverDrawsAnOutlineBox()
    {
        var css = ReadCss();

        var rule = Regex.Match(css, @"\.fr-active--sec:focus-visible\s*\{(?<body>[^}]*)\}", RegexOptions.Singleline);
        Assert.True(rule.Success, "FlowRing.razor.css has no .fr-active--sec:focus-visible rule.");

        var body = rule.Groups["body"].Value.Replace(" ", "");
        Assert.Contains("outline:none", body);
        Assert.DoesNotContain("solid", body);
        Assert.DoesNotContain("border-radius", body);
    }

    [Fact]
    public void SectionCentreFocus_LightsALine_LikeTheRingRootDoes()
    {
        var css = ReadCss();

        var rule = Regex.Match(css, @"\.fr-active--sec:focus-visible::after\s*\{(?<body>[^}]*)\}", RegexOptions.Singleline);
        Assert.True(rule.Success,
            "FlowRing.razor.css has no .fr-active--sec:focus-visible::after rule — the lit-line focus indicator (#4837) is gone.");

        var body = rule.Groups["body"].Value.Replace(" ", "");
        Assert.Contains("background:var(--take)", body);
    }

    private static string ReadCss()
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web",
            "Components", "Shared", "FlowRing.razor.css");
        Assert.True(File.Exists(path), $"FlowRing.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }
}

// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #4769 — .fr-active-label and .fr-peek-label were declared at `line-height:1`, and .fr (the ring's
// own wrapper) is overflow:hidden — a tight line box leaves no room below the baseline for a Cyrillic
// descender (у, р, ...), so it got clipped rather than merely tight. This guard reads the CSS source
// so a future edit cannot silently reintroduce line-height:1 on either label.
public sealed class FlowRingLabelLineHeightGuardTests
{
    [Theory]
    [InlineData("fr-active-label")]
    [InlineData("fr-peek-label")]
    public void Label_NeverGoesBackToATightLineHeight(string selector)
    {
        var css = ReadCss();

        // Anchored to the start of a line: `.fr-peek-label` also appears as part of the compound
        // selectors `.fr-prev:focus-visible .fr-peek-label` / `.fr-next:focus-visible .fr-peek-label`
        // earlier in the file, which a plain substring match would find first.
        var rule = Regex.Match(css, $@"^\.{selector}\s*\{{(?<body>[^}}]*)\}}", RegexOptions.Multiline);
        Assert.True(rule.Success, $"FlowRing.razor.css has no .{selector} rule.");

        var body = rule.Groups["body"].Value;
        var font = Regex.Match(body, @"font:\s*[^;]*;");
        Assert.True(font.Success, $".{selector} declares no `font:` shorthand.");
        Assert.DoesNotContain("/1 ", font.Value);
        Assert.DoesNotMatch(@"/1(px|em|rem)?\s", font.Value);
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

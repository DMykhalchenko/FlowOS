// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K6a (owner 07.11): one soft neumorphism everywhere. The raised and the pressed shape is ONE pair per theme in radzen-theme.css (--key-raise / --key-press); a component that draws volume writes the
// token, never a literal double shadow with a white highlight (the old --glyph-raise-sm carried a .8 glare of its own and was the "glow" on the light theme).
public sealed class SoftNeumorphismCssGuardTests
{
    [Fact]
    public void Theme_KeepsTheK6ProdValues_AndHasNoSofterRaise()
    {
        var theme = ReadText("src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css");

        // D52-K6b: K6a (#9742) is rolled back — the K6 values of prod stay; K6c then removed the one exception K6b had made for «Сьогодні».
        Assert.Contains("--key-raise: 3px 4px 9px rgba(140,120,90,.34), -2px -2px 6px rgba(255,255,255,.4);", theme);
        Assert.Contains("--key-press: inset 3px 3px 7px rgba(140,120,90,.36), inset -2px -2px 5px rgba(255,255,255,.35);", theme);
        Assert.Contains("--key-raise: 5px 5px 11px rgba(0,0,0,.55), -5px -5px 11px rgba(255,255,255,.05);", theme);
        Assert.Contains("--key-press: inset 3px 3px 7px rgba(0,0,0,.55), inset -3px -3px 7px rgba(255,255,255,.05);", theme);
        Assert.DoesNotContain("--key-raise-soft", theme);   // D52-K6c: the exception of K6b is gone — the face is the page gradient, «Сьогодні» is a key like the rest
    }

    [Fact]
    public void PressedAndChosenKeys_HaveTheThinLine_InBothThemes_AndRaisedKeysHaveNone()
    {
        var theme = ReadText("src", "Web", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css");

        // D52-K11: a pressed or chosen key is the inset plus a 1px neutral line, drawn with the shadow (the size does not change).
        Assert.Contains("--key-press-line: rgba(42,38,32,.12);", theme);
        Assert.Contains("--key-press-line: rgba(255,255,255,.08);", theme);
        Assert.Equal(2, Regex.Matches(theme, @"--glyph-press:\s*var\(--key-press\), 0 0 0 1px var\(--key-press-line\);").Count);
        Assert.Equal(2, Regex.Matches(theme, @"--glyph-sunk:\s*var\(--key-press\), 0 0 0 1px var\(--key-press-line\);").Count);
        Assert.DoesNotMatch(@"--key-raise:[^;]*--key-press-line", theme);
        Assert.DoesNotMatch(@"--glyph-raise(-sm)?:[^;]*--key-press-line", theme);
    }

    [Fact]
    public void TheRailsCurrentKey_IsPressedWithTheLine_NotWithTheBareInset()
    {
        var rail = ReadText("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowRail.razor.css");

        Assert.Matches(@"\.frl-keys \.frl-key\.is-on \.frl-ico\s*\{\s*box-shadow:\s*var\(--glyph-sunk\);", rail);
        Assert.Matches(@"\.frl-key--bell\.is-on\s*\{\s*box-shadow:\s*var\(--glyph-sunk\);", rail);
    }

    [Fact]
    public void NoComponent_DrawsVolumeWithALiteralWhiteHighlight()
    {
        var web = Path.Combine(RepoRoot(), "src", "Web", "FlowOS.Web");
        var offenders = Directory.EnumerateFiles(web, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".razor.css", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".css", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => Path.GetFileName(f) != "radzen-theme.css")
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"box-shadow\s*:([^;{}]*);").Select(m => (File: Path.GetRelativePath(web, f), Value: m.Groups[1].Value.Trim())))
            .Where(r => IsLiteralWhiteHighlightVolume(r.Value))
            .Select(r => $"{r.File}: {r.Value}")
            .ToList();

        Assert.True(offenders.Count == 0, $"Volume is --key-raise / --key-press (D52-K6a); a literal double shadow with a white highlight is refused outside radzen-theme.css. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void Detector_RefusesALiteralHighlight_AndAcceptsTokensAndRings()
    {
        Assert.True(IsLiteralWhiteHighlightVolume("3px 3px 7px rgba(140,120,90,.34), -3px -3px 7px rgba(255,255,255,.8)"));
        Assert.True(IsLiteralWhiteHighlightVolume("inset 2px 2px 5px rgba(0,0,0,.4), inset -2px -2px 5px #fff"));
        Assert.False(IsLiteralWhiteHighlightVolume("var(--key-raise)"));
        Assert.False(IsLiteralWhiteHighlightVolume("0 0 0 100px var(--paper) inset"));
        Assert.False(IsLiteralWhiteHighlightVolume("0 3px 10px rgba(0,0,0,.35)"));
    }

    private static bool IsLiteralWhiteHighlightVolume(string value) =>
        Regex.IsMatch(value, @"rgba\(\s*255\s*,\s*255\s*,\s*255|#fff(?![0-9a-f])", RegexOptions.IgnoreCase)
        && Regex.Matches(value, @"-?\d+px\s+-?\d+px").Count >= 2;

    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return dir!;
    }

    private static string ReadText(params string[] path) => File.ReadAllText(Path.Combine([RepoRoot(), .. path]));
}

// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K6a (owner 07.11): one soft neumorphism everywhere. The raised and the pressed shape is ONE pair per theme in radzen-theme.css (--key-raise / --key-press); a component that draws volume writes the
// token, never a literal double shadow with a white highlight (the old --glyph-raise-sm carried a .8 glare of its own and was the "glow" on the light theme).
public sealed class SoftNeumorphismCssGuardTests
{
    [Fact]
    public void Theme_KeepsTheK6ProdValues_AndOnlyTheLightThemeHasTheSofterRaiseForToday()
    {
        var theme = ReadText("src", "Web", "FlowOS.Web", "wwwroot", "css", "radzen-theme.css");

        // D52-K6b: K6a (#9742) is rolled back — the K6 values of prod stay, the one exception is --key-raise-soft for «Сьогодні», light only.
        Assert.Contains("--key-raise: 3px 4px 9px rgba(140,120,90,.34), -2px -2px 6px rgba(255,255,255,.4);", theme);
        Assert.Contains("--key-press: inset 3px 3px 7px rgba(140,120,90,.36), inset -2px -2px 5px rgba(255,255,255,.35);", theme);
        Assert.Contains("--key-raise: 5px 5px 11px rgba(0,0,0,.55), -5px -5px 11px rgba(255,255,255,.05);", theme);
        Assert.Contains("--key-press: inset 3px 3px 7px rgba(0,0,0,.55), inset -3px -3px 7px rgba(255,255,255,.05);", theme);
        Assert.Equal(1, Regex.Matches(theme, @"--key-raise-soft:").Count);
        Assert.Contains("--key-raise-soft: 3px 4px 9px rgba(140,120,90,.34), -2px -2px 6px rgba(255,255,255,.2);", theme);
        Assert.True(theme.IndexOf("--key-raise-soft:", StringComparison.Ordinal) < theme.IndexOf("--key-raise: 5px 5px 11px", StringComparison.Ordinal), "--key-raise-soft belongs to the light block");

        var calendar = ReadText("src", "Web", "FlowOS.Web", "Components", "Shared", "FlowCalendar.razor.css");
        Assert.Matches(@"\.fcal-today\s*\{[^{}]*box-shadow:\s*var\(--key-raise-soft, var\(--key-raise\)\)", calendar);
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

using System.Text.RegularExpressions;
using Xunit;

namespace FlowOS.Tests.Component;

// #2458 — a selected chip's element tint must use the theme-aware washi tokens (var(--wood)/--fire/
// --earth/--metal/--water), not hardcoded hex literals pinned to the light palette. The light-mode
// difference is invisible (which is how the original hex literals survived) — this guard reads the
// CSS source, not the rendered light-theme output, so it can't be fooled the same way.
public sealed class DisciplineChipsCssGuardTests
{
    [Theory]
    [InlineData("wood")]
    [InlineData("fire")]
    [InlineData("earth")]
    [InlineData("metal")]
    [InlineData("water")]
    public void SelectedChip_ElementTint_UsesTheThemeToken_NotAHexLiteral(string element)
    {
        var css = ReadCss();
        var rule = ExtractRuleBlock(css, $".chip--on.chip--{element}");

        Assert.Contains($"var(--{element})", rule);
        Assert.DoesNotMatch(new Regex("#[0-9a-fA-F]{3,8}"), rule);
    }

    private static string ReadCss()
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web",
            "Components", "Shared", "Settings", "DisciplineChips.razor.css");
        Assert.True(File.Exists(path), $"DisciplineChips.razor.css not found at {path}");
        return File.ReadAllText(path);
    }

    private static string ExtractRuleBlock(string css, string selector)
    {
        var match = Regex.Match(css, Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(match.Success, $"CSS rule '{selector}' not found in DisciplineChips.razor.css");
        return match.Groups["body"].Value;
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }
        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}

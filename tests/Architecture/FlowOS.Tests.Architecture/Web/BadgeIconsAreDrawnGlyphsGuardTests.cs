using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guards DEC-369's addendum (owner, 2026-10-19): a badge icon is one of a fixed set of glyphs that <c>FlowIcon</c> ALREADY draws — no
/// badge may name a key that renders nothing. The set lives in the domain (<see cref="BadgeSpec.IconKeys"/>) and the glyphs in a Razor
/// component, so nothing but this test ties the two: renaming or removing a glyph would otherwise leave a stored badge with a blank icon.
/// </summary>
public sealed class BadgeIconsAreDrawnGlyphsGuardTests
{
    private const string IconComponent = "src/Web/FlowOS.Web.UI/Components/Shared/FlowIcon.razor";

    [Fact]
    public void EveryBadgeIconKey_IsAGlyphFlowIconDraws()
    {
        var source = File.ReadAllText(Path.Combine(FindRepoRoot(), IconComponent));

        var undrawn = BadgeSpec.IconKeys.Where(k => !source.Contains($"case \"{k}\":", StringComparison.Ordinal)).ToList();

        Assert.True(undrawn.Count == 0,
            "Badge icon keys with no glyph in FlowIcon.razor (a badge with this key would render a blank icon): " + string.Join(", ", undrawn));
    }

    [Fact]
    public void TheGuardsOwnScan_CanAnswerNo_ItNamesAKeyThatIsNotDrawn()
    {
        // The control: a scan that has not shown it can say «missing» says nothing when it says «all present».
        var source = File.ReadAllText(Path.Combine(FindRepoRoot(), IconComponent));

        Assert.DoesNotContain("case \"lotus\":", source, StringComparison.Ordinal);
        Assert.Contains("case \"crown\":", source, StringComparison.Ordinal);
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

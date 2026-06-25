namespace FlowOS.Tests.Component;

// Guard for #1666: onboarding selection chips must have a clearly visible border in their resting
// state. The original defect used rgba(42,38,32,.18) — 18 % opacity — which is imperceptible on
// the paper background. The fix uses the --sumi-4 token (#b3a68d), a muted opaque colour.
public sealed class OnboardingChipBorderGuardTests
{
    [Theory]
    [InlineData("StudentOnboardingPage")]
    [InlineData("TeacherOnboardingPage")]
    [InlineData("HostOnboardingPage")]
    public void OnboardingChip_RestingBorder_IsNotLowOpacityRgba(string page)
    {
        var path = Path.Combine(
            FindRepoRoot(),
            "src", "Web", "FlowOS.Web", "Components", "Pages", "Onboarding",
            $"{page}.razor.css");

        Assert.True(File.Exists(path), $"{page}.razor.css not found at {path}");

        var css = File.ReadAllText(path);
        var rule = ExtractRuleBlock(css, ".ob-option");

        var borderLine = rule
            .Split('\n')
            .Select(l => l.Trim())
            .FirstOrDefault(l => l.StartsWith("border:", StringComparison.Ordinal));

        Assert.NotNull(borderLine);
        Assert.Contains("solid", borderLine);

        // Low-opacity rgba fallbacks render as near-invisible on the paper background. #1666.
        Assert.DoesNotContain("rgba(", borderLine);
    }

    private static string ExtractRuleBlock(string css, string selector)
    {
        var idx = css.IndexOf(selector + " {", StringComparison.Ordinal);
        if (idx < 0) idx = css.IndexOf(selector + "{", StringComparison.Ordinal);
        Assert.True(idx >= 0, $"CSS rule '{selector}' not found");

        var open = css.IndexOf('{', idx);
        var close = css.IndexOf('}', open);
        return css.Substring(open + 1, close - open - 1);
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

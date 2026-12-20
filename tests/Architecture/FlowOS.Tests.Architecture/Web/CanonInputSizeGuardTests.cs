using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Tier-1 canon guard (TRC-UI-CONTROLS-001, #1533): FlowLineField's .lf-input and any
/// .lf input descendant must not declare a font-size in px below 16px. iOS Safari
/// auto-zooms the viewport when a focused input's computed font-size is below 16px,
/// breaking the layout. The fix is font-size: 1rem (resolves to the user's base font,
/// default 16px) rather than a hardcoded px value below the threshold.
/// </summary>
public sealed class CanonInputSizeGuardTests
{
    private static readonly string FlowLineFieldCss = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowLineField.razor.css");

    private static readonly Regex CssRulePattern =
        new(@"([^{]+)\{([^}]+)\}", RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex SmallPxFontSize =
        new(@"font-size\s*:\s*(?:var\([^)]*,\s*)?(\d+)px", RegexOptions.Compiled);

    [Fact]
    public void LfInput_FontSize_IsNotBelowSixteenPx()
    {
        var css = File.ReadAllText(FlowLineFieldCss);
        var violations = new List<string>();

        foreach (Match rule in CssRulePattern.Matches(css))
        {
            var selector = rule.Groups[1].Value.Trim();
            var declarations = rule.Groups[2].Value;

            // Match only rules where .lf-input is the final styled subject.
            // Exclude combinator rules like ".lf-input:focus ~ .lf-label" which style
            // the label element, not the input, and legitimately use smaller font-sizes.
            bool isInputRule = Regex.IsMatch(selector.Trim(), @"\.lf-input(?::[^\s~+>]*)?\s*$") ||
                               Regex.IsMatch(selector.Trim(), @"\.lf\s+input(?::[^\s~+>]*)?\s*$");
            if (!isInputRule) continue;

            foreach (Match fs in SmallPxFontSize.Matches(declarations))
            {
                if (int.Parse(fs.Groups[1].Value) < 16)
                    violations.Add($"`{selector}` has font-size: {fs.Groups[1].Value}px (iOS auto-zoom threshold is 16px)");
            }
        }

        Assert.True(
            violations.Count == 0,
            $"FlowLineField .lf-input must not use font-size < 16px. Use 1rem instead. " +
            $"Violations:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    // #4802 — a native `type="date"` FlowLineField renders its segment text and calendar-picker icon
    // inside an internal shadow tree most `.lf-input` rules don't reach, so it reads as a raw OS
    // control next to a text FlowLineField unless these two shadow-part selectors are present.
    [Fact]
    public void LfInput_DateType_StylesTheShadowParts()
    {
        var css = File.ReadAllText(FlowLineFieldCss);
        Assert.Contains(".lf-input[type=\"date\"]::-webkit-datetime-edit-fields-wrapper", css, StringComparison.Ordinal);
        Assert.Contains(".lf-input[type=\"date\"]::-webkit-calendar-picker-indicator", css, StringComparison.Ordinal);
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

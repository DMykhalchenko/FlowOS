using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guard for FlowOS#5792 — Ціна's `.lf-label` (CreateSlotPage.razor.css) sat flush at `.lf`'s own
/// border edge, ignoring the `padding-left: 16px` that `FlowFieldRow.razor.css`'s
/// `.flow-field-two ::deep .lf:last-child` rule applies to Ціна as the row's last field. The label is
/// `position: absolute; left: 0` (FlowLineField.razor.css), and per the CSS spec an absolutely
/// positioned child's offset is measured against its containing block's padding EDGE — before any
/// padding-left — so `left: 0` never tracked the input, which is a normal-flow child and does respect
/// it. Live-measured at 390px: label x=192, input underline x=208; the label also sat flush against
/// the divider on Місткість's side. Leftover after #5741, which scoped this same selector to shrink
/// only the resting font-size and never touched `left`.
///
/// #6723 lifted the inset out of CreateSlotPage's one-row rule into FlowFieldRow.razor.css, where it
/// covers every two-up of line-fields (the practitioner event form had the same defect). The guard
/// follows the rule: it now reads FlowFieldRow's `.flow-field-two ::deep .lf:last-child .lf-label`.
///
/// Asserts a VALUE, not that a property is merely named — `left: 0` (the defect, spelled out) would
/// still satisfy a presence-only check.
/// </summary>
public sealed class CreateSlotPriceLabelInsetGuardTests
{
    private static readonly string RowCss = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowFieldRow.razor.css");

    private static readonly Regex CssRulePattern =
        new(@"([^{}]+)\{([^}]*)\}", RegexOptions.Singleline | RegexOptions.Compiled);

    // The rule this file targets is heavily commented above it by design — strip comments first or the
    // selector capture picks up trailing comment text and stops matching exactly.
    private static readonly Regex CssComment =
        new(@"/\*.*?\*/", RegexOptions.Singleline | RegexOptions.Compiled);

    [Fact]
    public void PriceLabel_IsInsetSixteenPixels_SoItTracksTheRowsOwnPaddingLeft()
    {
        var body = RuleBody(RowCss, ".flow-field-two ::deep .lf:last-child .lf-label");

        // `left: 0` — the state FlowLineField.razor.css's shared `.lf-label` rule already sets, and
        // exactly what FlowOS#5792 reported — must NOT pass. Only a non-zero inset matching
        // FlowFieldRow.razor.css's own hardcoded `padding-left: 16px` closes the gap.
        Assert.True(
            Regex.IsMatch(body, @"left\s*:\s*16px\b"),
            "FlowFieldRow's `.flow-field-two ::deep .lf:last-child .lf-label` rule must " +
            "declare `left: 16px` to match the `padding-left: 16px` FlowFieldRow.razor.css's " +
            "`.lf:last-child` rule applies to Ціна's `.lf` — an absolutely-positioned label's `left` is " +
            "measured against the containing block's padding edge, not its content edge, so it does not " +
            "track that padding on its own (FlowOS#5792). Rule body was:" +
            $"{Environment.NewLine}{body}");
    }

    /// <summary>Concatenates the declarations of every rule in <paramref name="cssFile"/> whose subject is exactly <paramref name="selector"/>.</summary>
    private static string RuleBody(string cssFile, string selector)
    {
        var css = CssComment.Replace(File.ReadAllText(cssFile), string.Empty);
        var bodies = CssRulePattern.Matches(css)
            .Where(m => m.Groups[1].Value
                .Split(',')
                .Any(s => s.Trim() == selector))
            .Select(m => m.Groups[2].Value)
            .ToList();

        Assert.True(bodies.Count > 0, $"No `{selector}` rule found in {cssFile} — the guard cannot answer.");
        return string.Join(Environment.NewLine, bodies);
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

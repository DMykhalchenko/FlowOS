using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Tier-1 canon guard (TRC-UI-DISCIPLINE-SELECTION-001, FlowOS#5475). The discipline filter shipped
/// as a 152px panel on the public directory, listing 37 disciplines through a 140px window with a
/// scrollbar on both axes. Two independent CSS defaults produced it and neither is visible in a diff:
/// a `.dms` root with no width sizes to `max-content` when its consumer lays it out as a flex item
/// (and its widest line is the uppercase label, not the trigger value), and a box declaring only
/// `overflow-y` has its other axis computed from `visible` to `auto` by CSS. Both fixes are one
/// declaration each, which is exactly why a later edit can drop one without noticing.
///
/// Every assertion here checks a VALUE, never that a property is merely named. `overflow-x: auto` and
/// `min-width: 0` are the two most plausible future edits to these rules, and both ARE the defect —
/// a guard satisfied by the property's presence would stay green through exactly the regression it
/// was written for (review finding on this file's first revision).
/// </summary>
public sealed class DisciplineMultiSelectPanelWidthGuardTests
{
    private static readonly string ComponentCss = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "DisciplineMultiSelect.razor.css");

    // The fix has two halves in two files. The floor width belongs to the component; keeping the page
    // that hosts it from gaining a horizontal scroll at 390px belongs to the page, and a guard that
    // read only the component would stay green while the public directory regressed.
    private static readonly string DirectoryPageCss = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Public", "PractitionerDirectoryPage.razor.css");

    private static readonly Regex CssRulePattern =
        new(@"([^{}]+)\{([^}]*)\}", RegexOptions.Singleline | RegexOptions.Compiled);

    // Comments are stripped before the rules are matched: a `/* … */` block sitting above a rule is
    // brace-free, so it lands inside the selector capture and `.dms` stops being an exact match. These
    // rules are heavily commented by design (each declaration carries the defect it closes), so this
    // is the normal case here, not an edge one.
    private static readonly Regex CssComment =
        new(@"/\*.*?\*/", RegexOptions.Singleline | RegexOptions.Compiled);

    [Fact]
    public void DmsRoot_DeclaresAMinWidth_SoThePanelIsNeverNarrowerThanItsRows()
    {
        var body = RuleBody(ComponentCss, ".dms");

        // A floor of `0` or `auto` is the state this guard exists to reject, not a weaker version of the
        // fix: both are what a flex item already computes to, so the property would be present and the
        // 152px panel would be back. Assert a real length with a non-zero leading digit.
        Assert.True(
            Regex.IsMatch(body, @"min-width\s*:\s*[^;]*[1-9]\d*(?:\.\d+)?(?:px|rem|em|ch|vw|%)"),
            "DisciplineMultiSelect's `.dms` root must declare a NON-ZERO `min-width` (canon component-canon.md §2, " +
            "FlowOS#5475). Without one the component inherits its consumer's intrinsic sizing, and a flex " +
            "consumer sizes it to max-content — the uppercase label. `min-width: 0`/`auto` is that same state " +
            $"spelled out, not a fix. Rule body was:{Environment.NewLine}{body}");
    }

    [Fact]
    public void DmsRows_StatesItsHorizontalOverflow_RatherThanLettingCssComputeIt()
    {
        var body = RuleBody(ComponentCss, ".dms-rows");

        // Naming the property is not the invariant — `overflow-x: auto` names it and IS the reported
        // defect. Only a value that refuses the second scroll axis passes.
        Assert.True(
            Regex.IsMatch(body, @"overflow-x\s*:\s*(hidden|clip)\b"),
            "DisciplineMultiSelect's `.dms-rows` scrolls vertically, so CSS computes its unspecified " +
            "horizontal axis from `visible` to `auto` — a scrollbar nobody authored. It must declare " +
            "`overflow-x: hidden` (or `clip`); `auto`/`scroll` is the defect FlowOS#5475 reported, spelled " +
            $"out. Canon component-canon.md §2. Rule body was:{Environment.NewLine}{body}");
    }

    [Fact]
    public void DmsName_ReleasesTheFlexMinContentFloor_SoALongNameWrapsInsteadOfWidening()
    {
        var body = RuleBody(ComponentCss, ".dms-name");

        // `anywhere` is load-bearing and `break-word` is not interchangeable with it: only `anywhere`
        // lowers the flex item's MIN-CONTENT size. With `break-word`, one long unbreakable name still
        // pushes .dms-row past the panel — and now that .dms-rows clips instead of scrolling, it would be
        // silently cut off rather than merely reachable by a scrollbar. Worse than the bug it replaced.
        Assert.True(
            Regex.IsMatch(body, @"min-width\s*:\s*0") && Regex.IsMatch(body, @"overflow-wrap\s*:\s*anywhere\b"),
            "A discipline name is a flex item whose default `min-width: auto` floors it at min-content, " +
            "which widens the row past the panel and reopens the horizontal scroll `.dms-rows` closes. " +
            "`.dms-name` must set `min-width: 0` and `overflow-wrap: anywhere` — `break-word` does NOT lower " +
            $"min-content size and would let a long name be clipped (FlowOS#5475). Rule body was:{Environment.NewLine}{body}");
    }

    [Fact]
    public void PdFilter_Wraps_SoThe280pxFloorDoesNotGiveTheDirectoryAHorizontalScrollAt390px()
    {
        var body = RuleBody(DirectoryPageCss, ".pd-filter");

        // Measured at 390px with a discipline selected: the 280px control and .pd-clear no longer share a
        // line, so without wrapping the row overflows and the PAGE gains the horizontal scroll the panel
        // just lost. This half lives in the page's own CSS, which is why the guard reads two files.
        Assert.True(
            Regex.IsMatch(body, @"flex-wrap\s*:\s*wrap\b"),
            "PractitionerDirectoryPage's `.pd-filter` is a flex row holding a control with a 280px floor " +
            "width plus `.pd-clear`. At 390px they do not fit on one line, so it must declare " +
            "`flex-wrap: wrap` or the page regains a horizontal scrollbar (FlowOS#5475, " +
            $"docs/ui/pages/practitioners/spec.md). Rule body was:{Environment.NewLine}{body}");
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

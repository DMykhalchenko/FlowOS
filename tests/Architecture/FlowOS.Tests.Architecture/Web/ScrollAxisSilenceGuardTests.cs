using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #5476 — CSS computes an unspecified `overflow-x` from `visible` to `auto` the moment `overflow-y`
// is set to `auto`/`scroll`, so every one-axis scroll box silently gains a second, unauthored axis: a
// horizontal scrollbar nobody wrote, waiting for content one pixel too wide. The defect is the
// SILENCE, not any particular value — this guard requires every such rule to state its horizontal
// axis explicitly, so the next reader sees a decision instead of a browser default.
//
// #5482 — THIS GUARD HAS NO EXCEPTION LIST, deliberately. It shipped with one entry
// (`DisciplineMultiSelect.razor.css`, pending #5478's component-scoped fix), and #5478 had in fact
// already merged when this guard landed — so the exception was stale on arrival and nobody could see
// it, because a skipped file and a clean file report identically. It was also keyed on the FILE, not
// the rule, so it silently excluded every future one-axis rule in that file too. If a surface really
// must scroll both ways, it says `overflow: auto` and this guard is satisfied by the rule itself;
// there is no case left that needs an allowlist. Do not reintroduce one — an exception that outlives
// its reason turns a green guard into an unexamined surface, which is the decay #5476 exists to stop.
//
// #5504 — the SAME mechanism, the OTHER direction. `.cls-filters` (StudioClassesPage) set
// `overflow-x: auto` with no `overflow-y` at all, so the browser computed overflow-y to `auto` too —
// not merely an unauthored scrollbar this time, but active clipping: the row's height was only its
// ~44px trigger height, so an absolutely-positioned `.cls-filter-panel` dropdown inside it was
// clipped to zero visible expansion. #5476's guard only checked this failure in the y→x direction;
// it reported this file clean because nothing there sets `overflow-y` at all. Same defect, mirrored.
// (Confirmed live, and worth recording: an explicit `overflow-y: visible` does NOT fix this — the
// spec forces a `visible` axis back to `auto` whenever the OTHER axis is non-visible, so `overflow-x:
// auto; overflow-y: visible` still computes to `auto`/`auto`. The two axes cannot disagree like that
// on one box; #5504's actual fix decides `overflow-y: hidden` here and adds a `:has(.cls-filter-open)`
// override to `overflow: visible` while a panel is open, since scrolling the row and reading an open
// panel don't happen at the same moment.)
public sealed class ScrollAxisSilenceGuardTests
{
    private static readonly Regex OverflowYAutoOrScroll =
        new(@"overflow-y\s*:\s*(auto|scroll)\b", RegexOptions.Compiled);

    // Presence alone is not enough: `overflow-x: auto|scroll` NAMES the property while reproducing
    // the exact defect (a second scroll axis), and `overflow-x: visible` is worse — CSS silently
    // recomputes a `visible` overflow-x back to `auto` whenever overflow-y isn't `visible` too (the
    // root mechanism #5476 is about), so a rule can spell the property out and still get the bug.
    // Only `hidden`/`clip` actually declare "this axis does not scroll" (#5478's own convention).
    private static readonly Regex OverflowXDecided =
        new(@"overflow-x\s*:\s*(hidden|clip)\b", RegexOptions.Compiled);

    private static readonly Regex OverflowXAutoOrScroll =
        new(@"overflow-x\s*:\s*(auto|scroll)\b", RegexOptions.Compiled);

    // Mirrors OverflowXDecided: `hidden`/`clip` declare "this axis does not scroll", and `visible` is
    // accepted too even though it recomputes to `auto` (the same silent-defect shape #5476 is about) —
    // this guard only requires the DECISION to be stated, not that the stated value survives the
    // override; #5504's own fix decides `overflow-y: hidden` here.
    private static readonly Regex OverflowYDecided =
        new(@"overflow-y\s*:\s*(visible|hidden|clip)\b", RegexOptions.Compiled);

    [Fact]
    public void EveryOneAxisScrollBox_DeclaresItsHorizontalOverflowExplicitly()
    {
        var repoRoot = FindRepoRoot();
        var componentsRoot = Path.Combine(repoRoot, "src", "Web", "FlowOS.Web", "Components");
        var cssFiles = WebSources.Enumerate(componentsRoot, "*.razor.css", SearchOption.AllDirectories).ToArray();

        Assert.True(cssFiles.Length > 0, $"No .razor.css files found under {componentsRoot}.");

        var silentRules = new List<string>();

        foreach (var file in cssFiles)
        {
            var css = StripComments(File.ReadAllText(file));
            foreach (var block in ExtractRuleBlocks(css))
            {
                if (OverflowYAutoOrScroll.IsMatch(block) && !OverflowXDecided.IsMatch(block))
                    silentRules.Add($"{WebSources.Relative(repoRoot, file)}: {Truncate(block)}");
            }
        }

        Assert.True(silentRules.Count == 0,
            "The following rules set `overflow-y: auto|scroll` without an `overflow-x: hidden|clip` " +
            "decision, so the browser silently gives them a second, unauthored scroll axis (#5476). A " +
            "surface that genuinely wants both axes to scroll should use the `overflow: auto` " +
            "shorthand instead of a separate `overflow-x: auto|scroll`, which is indistinguishable " +
            "from the defect this guard exists to catch:\n" +
            string.Join('\n', silentRules));
    }

    [Fact]
    public void EveryOneAxisScrollBox_DeclaresItsVerticalOverflowExplicitly()
    {
        var repoRoot = FindRepoRoot();
        var componentsRoot = Path.Combine(repoRoot, "src", "Web", "FlowOS.Web", "Components");
        var cssFiles = WebSources.Enumerate(componentsRoot, "*.razor.css", SearchOption.AllDirectories).ToArray();

        Assert.True(cssFiles.Length > 0, $"No .razor.css files found under {componentsRoot}.");

        var silentRules = new List<string>();

        foreach (var file in cssFiles)
        {
            var css = StripComments(File.ReadAllText(file));
            foreach (var block in ExtractRuleBlocks(css))
            {
                if (OverflowXAutoOrScroll.IsMatch(block) && !OverflowYDecided.IsMatch(block))
                    silentRules.Add($"{WebSources.Relative(repoRoot, file)}: {Truncate(block)}");
            }
        }

        Assert.True(silentRules.Count == 0,
            "The following rules set `overflow-x: auto|scroll` without an explicit `overflow-y: " +
            "visible|hidden|clip` decision, so the browser silently computes overflow-y to `auto` too " +
            "(#5476's mechanism, the other axis) — which does not merely add an unauthored scrollbar, " +
            "it actively CLIPS any absolutely-positioned descendant (e.g. a dropdown panel) to the " +
            "row's own content height (#5504):\n" +
            string.Join('\n', silentRules));
    }

    // Strips `/* ... */` comments before scanning — CalendarPage.razor.css's own comment prose
    // ("overflow-y:auto engages") reads as a real declaration to a naive text match otherwise, and
    // that file declares no such property itself (it engages FlowMasterDetail's, ::deep, from a
    // sibling file already covered by its own scan).
    private static readonly Regex CssComment = new(@"/\*.*?\*/", RegexOptions.Compiled | RegexOptions.Singleline);

    private static string StripComments(string css) => CssComment.Replace(css, " ");

    // Mirrors the line-based sweep from #5476's own repro script rather than a full brace-depth parse:
    // any line opening a `{` restarts the accumulator at that selector, so a rule nested inside
    // `@media` is isolated at the INNER selector, not merged with sibling rules sharing the same
    // media block (a real brace-depth parse would wrongly let an unrelated sibling's `overflow-x`
    // satisfy a different rule's missing one).
    private static IEnumerable<string> ExtractRuleBlocks(string css)
    {
        var inBlock = false;
        var buf = new System.Text.StringBuilder();
        foreach (var line in css.Split('\n'))
        {
            if (line.Contains('{'))
            {
                inBlock = true;
                buf.Clear();
            }

            if (inBlock)
                buf.Append(line).Append(' ');

            if (line.Contains('}'))
            {
                if (inBlock)
                    yield return buf.ToString();
                inBlock = false;
            }
        }
    }

    private static string Truncate(string block)
    {
        var flat = block.Replace('\n', ' ').Replace('\r', ' ').Trim();
        return flat.Length > 80 ? flat[..80] + "…" : flat;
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

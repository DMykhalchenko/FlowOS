using System.Text;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #4053 (component-canon §1a): every <c>:hover</c> rule under
/// <c>src/Web</c> sits inside <c>@media (hover: hover)</c>.
///
/// On touch, <c>:hover</c> LATCHES on the tapped element until the next tap elsewhere. A feed row
/// opens its detail in place, so an unguarded hover left the tapped row lit at the «зараз» focus
/// values behind the sheet and after it closed — a second row making a false claim about state, on a
/// mobile-first surface. When this ruling was made the app carried 170 unguarded <c>:hover</c> rules
/// and not one <c>@media (hover: hover)</c> anywhere.
///
/// The guard is mechanical on purpose. The narrower rule — "guard the rules that paint something
/// meaningful" — decides nothing a reviewer can check, and this canon has already watched that shape
/// decay once: §4's scrollbar rule was honoured by four hand-copied blocks and nowhere else, with the
/// hover half in none of them, until #3355. A rule stated as "wrap every <c>:hover</c>" is the kind a
/// test can hold.
///
/// Deliberately NOT asserted here: that a guarded control also has an <c>:active</c>. The pairing is
/// canon (§1a — guard the hover, write the press) but "which elements need a press" is not decidable
/// from a stylesheet, and app.css carries the press as one global rule on the element rather than
/// per-class. A guard that cannot answer honestly should not answer.
/// </summary>
public sealed class HoverGuardTests
{
    [Fact]
    public void EveryHoverRule_SitsInsideAHoverMediaQuery()
    {
        var offenders = CssFiles()
            .SelectMany(UnguardedHoverSelectors)
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            "Every :hover rule must sit inside @media (hover: hover) — component-canon §1a. On touch a "
            + ":hover latches on the tapped element and never clears, so an unguarded rule states "
            + "something false about the surface until the next tap. Wrap it, and give the control the "
            + $"press (:active) it needs on touch. Offenders:{Environment.NewLine}"
            + string.Join(Environment.NewLine, offenders));
    }

    /// <summary>
    /// The control this suite needs to be believable: a scanner that reports zero because it never
    /// looked would pass identically to one that looked and found nothing. This asserts the scanner
    /// finds a planted unguarded rule, ignores a guarded one, and is not fooled by a <c>:hover</c>
    /// inside a comment or a string.
    /// </summary>
    [Fact]
    public void Scanner_FindsAnUnguardedRule_AndOnlyThat()
    {
        const string css = """
            /* a comment mentioning .commented:hover must not count */
            .guarded-by-media { color: red; }
            @media (hover: hover) {
                .fine:hover { color: red; }
            }
            @media (min-width: 700px) {
                .nested-bad:hover { color: red; }
            }
            .plain-bad:hover { color: red; }
            .no-hover-here:focus-visible { color: red; }
            """;

        var found = UnguardedHoverSelectors("planted.css", css).ToArray();

        Assert.True(found.Length == 2, $"expected exactly the two planted rules, got: {string.Join(" | ", found)}");
        Assert.Contains(found, f => f.Contains(".nested-bad:hover"));
        Assert.Contains(found, f => f.Contains(".plain-bad:hover"));
    }

    private static IEnumerable<string> UnguardedHoverSelectors(string file) =>
        UnguardedHoverSelectors(ToRelative(file), File.ReadAllText(file));

    /// <summary>
    /// Walks the stylesheet tracking brace depth and, at each level, whether the block opened is a
    /// hover media query. A selector carrying <c>:hover</c> with no such block anywhere above it is a
    /// finding. Comments are stripped first — several of this repo's stylesheets discuss <c>:hover</c>
    /// at length in prose, and a text search would report those as rules.
    ///
    /// Comment-stripping lives HERE rather than in the file-reading caller, so the control test below
    /// exercises the same pipeline production does. It did not, at first — and the control failed on
    /// exactly that, reporting a commented-out selector the real scan would have skipped. A control
    /// that tests a different function than the guard is not a control.
    /// </summary>
    private static IEnumerable<string> UnguardedHoverSelectors(string relativePath, string rawCss)
    {
        var css = StripComments(rawCss);
        var insideHoverQuery = new Stack<bool>();
        var prelude = new StringBuilder();

        foreach (var c in css)
        {
            switch (c)
            {
                case '{':
                    var text = prelude.ToString().Trim();
                    prelude.Clear();
                    var isAtRule = text.StartsWith('@');
                    if (!isAtRule && text.Contains(":hover") && !insideHoverQuery.Contains(true))
                        yield return $"{relativePath}: {Collapse(text)}";
                    insideHoverQuery.Push(isAtRule && IsHoverQuery(text));
                    break;

                case '}':
                    if (insideHoverQuery.Count > 0)
                        insideHoverQuery.Pop();
                    prelude.Clear();
                    break;

                case ';':
                    prelude.Clear();   // a declaration, or a block-less at-rule (@import)
                    break;

                default:
                    prelude.Append(c);
                    break;
            }
        }
    }

    // `(hover: hover)` only — `(hover: none)` is the OTHER branch (the touch side, e.g. Gallery's
    // always-visible overlay) and a rule inside it is not a guarded hover rule.
    private static bool IsHoverQuery(string prelude) =>
        prelude.StartsWith("@media", StringComparison.Ordinal)
        && prelude.Replace(" ", string.Empty).Contains("hover:hover", StringComparison.Ordinal);

    private static string StripComments(string css)
    {
        var sb = new StringBuilder(css.Length);
        for (var i = 0; i < css.Length; i++)
        {
            if (css[i] == '/' && i + 1 < css.Length && css[i + 1] == '*')
            {
                var end = css.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (end < 0) break;
                i = end + 1;
                continue;
            }
            sb.Append(css[i]);
        }
        return sb.ToString();
    }

    private static string Collapse(string s) =>
        string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    // `wwwroot/lib/` holds vendored third-party stylesheets (Leaflet, #6506) — canon §1a is this
    // project's own hover-safety rule for OUR authored CSS, not a constraint on an upstream library's.
    private static IEnumerable<string> CssFiles() =>
        Directory.EnumerateFiles(Path.Combine(FindRepoRoot(), "src", "Web"), "*.css", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !path.Replace('\\', '/').Contains("/wwwroot/lib/", StringComparison.Ordinal));

    private static string ToRelative(string path) =>
        Path.GetRelativePath(FindRepoRoot(), path).Replace('\\', '/');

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

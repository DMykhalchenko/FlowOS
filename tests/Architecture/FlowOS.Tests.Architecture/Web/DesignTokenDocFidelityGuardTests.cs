using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #4131 — <c>design-tokens.md</c> documented <c>--rose-ink</c> as <c>#a3452e</c> / <c>#cf7d68</c>, and
/// those are not merely stale values: they are the two that were MEASURED AND REJECTED for failing WCAG
/// AA against the surfaces the ink is actually used on, which is why #3590 retuned them to
/// <c>#903d29</c> / <c>#d58c79</c>. So the doc named the failure in BOTH themes.
///
/// That matters more than an ordinary typo because <c>design-tokens.md</c> is the artifact AGENTS.md and
/// the frontend-ux skill point builders at. The doc's own line 6 says <c>radzen-theme.css</c> wins where
/// the two disagree — but a builder reading a table has no signal that the row in front of them IS one
/// of the disagreements, and the entire point of a token table is not having to open the CSS.
///
/// So this guard asserts the doc against the stylesheet, rather than a human re-reading both. Two facts,
/// because the doc states values in two shapes:
/// <list type="bullet">
///   <item>a token TABLE ROW — <c>| `--tok` | `#light` | `#dark` |</c> or <c>| `--tok` | `#light` | prose |</c>
///     — must agree with the declaration (<see cref="EveryTokenTableRow_MatchesTheStylesheet"/>);</item>
///   <item>any OTHER hex in the doc — prose, a parenthetical, a description cell — must at least be a
///     value the stylesheet still declares somewhere, unless its line marks it historical
///     (<see cref="EveryProseHex_IsEitherLiveOrMarkedHistorical"/>). This is the half that catches
///     #4131: the rose-ink pair was written in PROSE, in a section no table covers.</item>
/// </list>
///
/// The stylesheet's COMMENTS are stripped before collecting live values, and that is load-bearing rather
/// than tidiness: <c>radzen-theme.css</c> records both rejected values in its own comments, explaining why
/// they were rejected. A guard that read the file as flat text would find <c>#a3452e</c> present and
/// report the doc as correct — passing for precisely the reason the bug exists.
/// </summary>
public sealed class DesignTokenDocFidelityGuardTests
{
    private const string DocPath = "docs/ui/design-tokens.md";
    private const string CssPath = "src/Web/FlowOS.Web.UI/wwwroot/css/radzen-theme.css";

    /// <summary>
    /// A hex on one of these lines is quoted as history — the value a token USED to have, and the reason
    /// it changed. Deliberately narrow: the marker must be on the same line as the hex, so a section that
    /// merely discusses the past cannot exempt a live claim three paragraphs later.
    /// </summary>
    private static readonly string[] HistoricalMarkers =
        ["was ", "until #", "Retuned from", "retuned from", "do not reintroduce", "Migrated", "migrated"];

    private static readonly Regex TokenTableRow = new(
        @"^\|\s*`(--[a-z0-9-]+)`\s*\|\s*`(#[0-9a-fA-F]{6})`\s*\|\s*(?<third>[^|]*)\|",
        RegexOptions.Compiled);

    private static readonly Regex BareHex = new(@"`?(#[0-9a-fA-F]{6})`?", RegexOptions.Compiled);
    private static readonly Regex Declaration = new(@"(--[a-z0-9-]+)\s*:\s*(#[0-9a-fA-F]{6})\s*;", RegexOptions.Compiled);

    [Fact]
    public void EveryTokenTableRow_MatchesTheStylesheet()
    {
        var (light, dark) = ReadDeclaredTokens();
        var drift = new List<string>();
        var checkedRows = 0;

        foreach (var (line, n) in DocLines())
        {
            var row = TokenTableRow.Match(line);
            if (!row.Success)
                continue;

            var token = row.Groups[1].Value;
            var documentedLight = row.Groups[2].Value;

            // A token the stylesheet does not declare at all is out of scope here: the doc also lists
            // rgba() tokens, aliases and tokens defined in app.css. Only a value the CSS states can drift
            // from one the doc states.
            if (!light.TryGetValue(token, out var liveLight))
                continue;

            checkedRows++;
            if (!liveLight.Equals(documentedLight, StringComparison.OrdinalIgnoreCase))
                drift.Add($"{DocPath}:{n} {token} light: doc {documentedLight}, css {liveLight}");

            // The dark-overrides tables put the dark value in column 3; every other table puts prose
            // there. A bare hex is the tell, and prose that merely mentions a hex is picked up by the
            // second fact instead.
            var third = row.Groups["third"].Value.Trim();
            var thirdHex = BareHex.Match(third);
            if (!thirdHex.Success || thirdHex.Value.Trim('`').Length != third.Trim('`').Length)
                continue;

            if (dark.TryGetValue(token, out var liveDark)
                && !liveDark.Equals(thirdHex.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
                drift.Add($"{DocPath}:{n} {token} dark: doc {thirdHex.Groups[1].Value}, css {liveDark}");
        }

        Assert.Empty(drift);

        // The control. Every assertion above is "nothing drifted", which a parser that matched no rows
        // satisfies perfectly — and a table-format change is exactly what would silently produce that.
        Assert.True(checkedRows > 30, $"only {checkedRows} token rows were checked — the row parser has lost the table format, so 'no drift' means nothing.");
    }

    [Fact]
    public void EveryProseHex_IsEitherLiveOrMarkedHistorical()
    {
        var (light, dark) = ReadDeclaredTokens();
        var liveValues = light.Values.Concat(dark.Values).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var orphans = new List<string>();
        var checkedHexes = 0;

        foreach (var (line, n) in DocLines())
        {
            if (TokenTableRow.IsMatch(line) || HistoricalMarkers.Any(m => line.Contains(m, StringComparison.Ordinal)))
                continue;

            foreach (Match hex in BareHex.Matches(line))
            {
                checkedHexes++;
                if (!liveValues.Contains(hex.Groups[1].Value))
                    orphans.Add($"{DocPath}:{n} {hex.Groups[1].Value} — no token in {Path.GetFileName(CssPath)} has this value");
            }
        }

        Assert.Empty(orphans);
        Assert.True(checkedHexes > 0, "no prose hex was checked — this fact is asserting on an empty set.");
    }

    private static IEnumerable<(string Line, int Number)> DocLines()
        => File.ReadAllLines(Path.Combine(RepoRoot(), DocPath)).Select((line, i) => (line, i + 1));

    /// <summary>
    /// Light and dark token declarations, comments stripped. Deliberately a local parser rather than a
    /// call into <see cref="InkContrastGuardTests"/>'s: that one is private, and its block reader answers
    /// a different question (it resolves aliases and last-wins redefinitions for a contrast calculation).
    /// Extracting a shared reader out of a thousand-line suite is worth doing on purpose, not as a side
    /// effect of a doc fix.
    /// </summary>
    private static (Dictionary<string, string> Light, Dictionary<string, string> Dark) ReadDeclaredTokens()
    {
        var css = File.ReadAllText(Path.Combine(RepoRoot(), CssPath));
        css = Regex.Replace(css, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);

        var darkStart = css.IndexOf("[data-theme=\"dark\"]", StringComparison.Ordinal);
        Assert.True(darkStart > 0, "the dark theme block was not found — this guard cannot read what it asserts on.");

        return (Collect(css[..darkStart]), Collect(css[darkStart..]));

        static Dictionary<string, string> Collect(string block)
        {
            var tokens = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Match m in Declaration.Matches(block))
                tokens[m.Groups[1].Value] = m.Groups[2].Value;
            return tokens;
        }
    }

    private static string RepoRoot()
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

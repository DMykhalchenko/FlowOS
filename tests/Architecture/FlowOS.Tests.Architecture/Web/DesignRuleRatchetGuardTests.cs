namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Ratchet guards for eight design rules (D44-A3, DEC-345 item 3). Each rule has a per-file
/// baseline of the violations that exist today. A file may not exceed its baseline and a file
/// absent from the baseline may have none; when a count FALLS the baseline must be lowered in the
/// same change, so the number can only ever go down.
///
/// Scope: every <c>*.razor.css</c> under Components and the top-level <c>wwwroot/css/*.css</c>.
/// Rules (canon: docs/ui/redesign/decisions-D44-delivery-process.md §A3, decisions-D45-validation.md):
///  - a disabled control is expressed by state, not by <c>cursor: not-allowed</c>;
///  - <c>outline: none</c> is allowed only on a <c>:focus-visible</c> rule that supplies its own ring;
///  - easing is a <c>--ease-*</c> token, not a literal <c>cubic-bezier()</c>;
///  - colour is a token, not a hex / rgb / hsl literal;
///  - a curve is a <c>--ease-*</c> token, not the keyword <c>ease</c> / <c>ease-in</c> / <c>ease-out</c> / <c>ease-in-out</c> (DEC-335, #7618);
///  - a time in <c>transition</c> / <c>animation</c> is a <c>--dur-*</c> token, not a literal <c>.2s</c> / <c>150ms</c> (a delay counts too);
///  - a focus ring is <c>outline: var(--focus-ring)</c>, not a hand-written <c>outline: 2px solid var(--take)</c> (D41-F1, DEC-333, #8474);
///  - every <c>outline: none / 0</c> — on <c>:focus-visible</c> or not — is a rule that must carry its own visible replacement, so the total only falls (D41-F1/F1a, #8474).
/// </summary>
public sealed class DesignRuleRatchetGuardTests
{
    private static readonly string Root = FindRepoRoot();

    private static readonly string WebRoot = Path.Combine(Root, "src", "Web", "FlowOS.Web");

    // Per-file baselines live in Web/Baselines/<rule>.txt. Remove a line when its count reaches zero; never add or raise one.
    private static readonly IReadOnlyDictionary<string, int> NotAllowedBaseline = LoadBaseline("not-allowed.txt");

    private static readonly IReadOnlyDictionary<string, int> OutlineBaseline = LoadBaseline("outline-no-focus-visible.txt");

    private static readonly IReadOnlyDictionary<string, int> BezierBaseline = LoadBaseline("cubic-bezier-outside-ease.txt");

    private static readonly IReadOnlyDictionary<string, int> ColorBaseline = LoadBaseline("color-literals.txt");

    private static readonly IReadOnlyDictionary<string, int> EaseKeywordBaseline = LoadBaseline("ease-keywords.txt");

    private static readonly IReadOnlyDictionary<string, int> TimeLiteralBaseline = LoadBaseline("motion-time-literals.txt");

    private static readonly IReadOnlyDictionary<string, int> OwnRingBaseline = LoadBaseline("own-take-ring.txt");

    private static readonly IReadOnlyDictionary<string, int> OutlineNoneTotalBaseline = LoadBaseline("outline-none-total.txt");

    // One file per rule (#7706), sorted by path, so a page rewrite edits only the lines of the files it
    // touched and two parallel PRs do not collide on one source file.
    private static IReadOnlyDictionary<string, int> LoadBaseline(string file)
    {
        var path = Path.Combine(Root, "tests", "Architecture", "FlowOS.Tests.Architecture", "Web", "Baselines", file);
        var baseline = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in File.ReadAllLines(path))
        {
            if (line.Length == 0 || line[0] == '#')
                continue;

            var parts = line.Split('\t');
            baseline[parts[0]] = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
        }

        return baseline;
    }

    [Fact]
    public void CursorNotAllowed_NeverRisesAboveBaseline() =>
        AssertRatchet("cursor: not-allowed", "D44-A3 / DEC-345", NotAllowedBaseline, c => c.NotAllowed);

    [Fact]
    public void OutlineNone_WithoutFocusVisible_NeverRisesAboveBaseline() =>
        AssertRatchet("outline: none without :focus-visible", "D41 focus / DEC-345", OutlineBaseline, c => c.OutlineNoFocusVisible);

    [Fact]
    public void CubicBezier_OutsideEaseTokens_NeverRisesAboveBaseline() =>
        AssertRatchet("cubic-bezier outside --ease-*", "D44-A3 / DEC-345", BezierBaseline, c => c.BezierOutsideEase);

    [Fact]
    public void ColorLiterals_OutsideTokens_NeverRiseAboveBaseline() =>
        AssertRatchet("hex / rgb / hsl literal outside tokens", "D44-A3 / DEC-345", ColorBaseline, c => c.ColorLiterals);

    [Fact]
    public void EaseKeyword_OutsideEaseTokens_NeverRisesAboveBaseline() =>
        AssertRatchet("ease keyword instead of --ease-*", "D41-V1 / DEC-335", EaseKeywordBaseline, c => c.EaseKeywords);

    [Fact]
    public void MotionTimeLiteral_OutsideDurationTokens_NeverRisesAboveBaseline() =>
        AssertRatchet("time literal in transition/animation instead of --dur-*", "D41-V1 / DEC-335", TimeLiteralBaseline, c => c.MotionTimeLiterals);

    [Fact]
    public void OwnTakeRing_InsteadOfFocusRingToken_NeverRisesAboveBaseline() =>
        AssertRatchet("outline: 2px solid var(--take) instead of var(--focus-ring)", "D41-F1 / DEC-333", OwnRingBaseline, c => c.OwnTakeRings);

    [Fact]
    public void OutlineNone_AnyKind_NeverRisesAboveBaseline() =>
        AssertRatchet("outline: none / 0, each needs a visible replacement", "D41-F1a / DEC-333", OutlineNoneTotalBaseline, c => c.OutlineNoneTotal);

    [Fact]
    public void AProseMentionOfARule_IsNotABreach()
    {
        var css = "/* never cursor: not-allowed, outline: none or #fff */ .a { color: var(--c); }";

        Assert.Equal(new DesignRuleScanner.Counts(0, 0, 0, 0), DesignRuleScanner.Scan(css));
    }

    [Fact]
    public void RealBreaches_AreStillCounted()
    {
        var css = """
            .a { cursor: not-allowed; outline: none; color: #fff; }
            .b:focus-visible { outline: none; box-shadow: 0 0 0 2px var(--ring); }
            .c { transition: all .2s cubic-bezier(.4,0,.2,1); background: rgba(0,0,0,.5); }
            :root { --ease-out: cubic-bezier(0,0,.2,1); --brand: #123456; }
            """;

        Assert.Equal(new DesignRuleScanner.Counts(1, 1, 1, 2, 0, 1, 2, 0), DesignRuleScanner.Scan(css));
    }

    [Fact]
    public void OnlyAHandWrittenTakeRing_IsCountedAsOwn()
    {
        var css = """
            .a:focus-visible { outline: 2px solid var(--take); outline-offset: 2px; }
            .b:focus-visible { outline: 2px solid var(--take-ink); }
            .c:focus-visible { outline: var(--focus-ring); outline-offset: 2px; }
            """;

        Assert.Equal(2, DesignRuleScanner.Scan(css).OwnTakeRings);
    }

    [Fact]
    public void MotionKeywordsAndLiterals_AreCountedOnlyWhereTheyAreWritten()
    {
        var css = """
            .a { transition: color .15s ease, background 120ms ease-in-out; }
            .b { transition: color var(--dur-hover) var(--ease-std); animation: x var(--dur-sheet) var(--ease-out) backwards; }
            .c { animation: pulse 1.4s ease-in-out infinite; animation-delay: .27s; }
            .d { margin: 0 .5s; content: "ease 2s"; width: calc(100% - 2s); }
            :root { --dur-hover: 120ms; --ease-std: cubic-bezier(.2, 0, 0, 1); }
            """;

        var counts = DesignRuleScanner.Scan(css);

        Assert.Equal(3, counts.EaseKeywords);
        Assert.Equal(4, counts.MotionTimeLiterals);
    }

    private static void AssertRatchet(
        string rule,
        string canon,
        IReadOnlyDictionary<string, int> baseline,
        Func<DesignRuleScanner.Counts, int> pick)
    {
        var actual = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var file in StyleFiles())
        {
            var n = pick(DesignRuleScanner.Scan(File.ReadAllText(file)));
            if (n > 0)
                actual[ToRelative(file)] = n;
        }

        var rose = actual
            .Where(kv => kv.Value > baseline.GetValueOrDefault(kv.Key))
            .Select(kv => $"{kv.Key}: {baseline.GetValueOrDefault(kv.Key)} -> {kv.Value}")
            .ToList();

        var fell = baseline
            .Where(kv => actual.GetValueOrDefault(kv.Key) < kv.Value)
            .Select(kv => $"{kv.Key}: {kv.Value} -> {actual.GetValueOrDefault(kv.Key)}")
            .ToList();

        var current = string.Join(Environment.NewLine, actual.Select(kv => $"        [\"{kv.Key}\"] = {kv.Value},"));

        Assert.True(
            rose.Count == 0,
            $"Rule '{rule}' ({canon}) — new violations; fix them, the baseline only shrinks:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, rose)}");

        Assert.True(
            fell.Count == 0,
            $"Rule '{rule}' ({canon}) — violations were removed; lower the baseline to the current counts:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, fell)}"
            + $"{Environment.NewLine}Current counts:{Environment.NewLine}{current}");
    }

    private static IEnumerable<string> StyleFiles()
    {
        var components = Path.Combine(WebRoot, "Components");
        foreach (var f in Directory.EnumerateFiles(components, "*.razor.css", SearchOption.AllDirectories))
            if (!IsBuildArtifact(f))
                yield return f;

        var shared = Path.Combine(WebRoot, "..", "FlowOS.Web.UI", "wwwroot", "css");
        foreach (var f in Directory.EnumerateFiles(shared, "*.css", SearchOption.TopDirectoryOnly))
            yield return f;
    }

    private static bool IsBuildArtifact(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
        || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}");

    private static string ToRelative(string path) =>
        Path.GetRelativePath(Root, path).Replace('\\', '/');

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

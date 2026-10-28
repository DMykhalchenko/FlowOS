// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Ratchet for D41-F6a (#7738): the confirmation of a destructive action is a STEP in the same sheet, not the same dock
/// key changing its label in place. Today every confirmation is the second — a <c>DockKeyKind.Danger</c> key that flips
/// from «Скасувати» to «Підтвердити» on the same button, so the focus stays on it and a second Enter confirms. The shared
/// confirmation component (E3) is the replacement, and each place migrates in the PR that rewrites its page (D44-R3);
/// until then nothing new may be built in the old shape.
///
/// So: <c>DockKeyKind.Danger</c> in code (comments stripped) may appear only where it already does. The per-file baseline
/// <c>Baselines/dock-danger-keys.txt</c> is the list of those places — the same shape and the same rule as the CSS
/// ratchets next to it: a file may not exceed its count, a file absent from the list may have none, and when a count FALLS
/// the baseline must be lowered in the same change, so the list can only shrink. A place that migrates removes its line.
///
/// The confirmation component (<c>FlowConfirmStep</c>, #7752) is exempt by NAME — <see cref="ConfirmationComponentFiles"/>.
/// The dock that DRAWS the key (<see cref="RendererFiles"/>) is exempt for a different reason: it renders the kind and
/// arms nothing. Counts: 21 uses in 14 files, before the component; 20 in 13 files are places.
/// </summary>
public sealed class DockDangerKeyRatchetGuardTests
{
    private const string Token = "DockKeyKind.Danger";

    private static readonly string Root = FindRepoRoot();

    private static readonly string WebRoot = Path.Combine(Root, "src", "Web", "FlowOS.Web");

    /// <summary>Repo-relative paths of the confirmation component (D41-F6a, #7752).</summary>
    private static readonly HashSet<string> ConfirmationComponentFiles =
        new(StringComparer.Ordinal) { "src/Web/FlowOS.Web/Components/Shared/FlowConfirmStep.razor" };

    /// <summary>
    /// The dock itself. <c>FlowDock</c> maps the kind to the class <c>dk-act--danger</c> when it DRAWS a key; it arms no confirmation and is not a place to migrate, so it is not counted
    /// (the reply of 2026-10-15 (b)). It is named here, not left in the baseline, so the exemption has a reason where a reader will look for one.
    /// </summary>
    private static readonly HashSet<string> RendererFiles =
        new(StringComparer.Ordinal)
        {
            "src/Web/FlowOS.Web/Components/Shared/FlowDock.razor",
            // #7320 — the same keys drawn as a bar at the foot of a detail panel on 768–1023 (FlowPanelActions): it maps the kind to a class and arms nothing.
            "src/Web/FlowOS.Web/Components/Shared/FlowPanelActions.razor",
        };

    private static readonly Regex BlockComments =
        new(@"/\*.*?\*/|@\*.*?\*@", RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex LineComments =
        new(@"//[^\r\n]*", RegexOptions.Compiled);

    private static readonly Regex Use =
        new(@"(?<![\w.])DockKeyKind\.Danger\b", RegexOptions.Compiled);

    [Fact]
    public void DockKeyKindDanger_OutsideTheConfirmationComponent_NeverRisesAboveBaseline()
    {
        var baseline = LoadBaseline();
        var actual = CurrentUses();

        var rose = actual
            .Where(kv => kv.Value > baseline.GetValueOrDefault(kv.Key))
            .Select(kv => $"{kv.Key}: {baseline.GetValueOrDefault(kv.Key)} -> {kv.Value}")
            .ToList();

        var fell = baseline
            .Where(kv => actual.GetValueOrDefault(kv.Key) < kv.Value)
            .Select(kv => $"{kv.Key}: {kv.Value} -> {actual.GetValueOrDefault(kv.Key)}")
            .ToList();

        Assert.True(
            rose.Count == 0,
            $"`{Token}` is a use of the OLD confirmation shape (the same dock key changes its label in place, D41-F6a). "
            + "A new place must use the confirmation step instead; the baseline only shrinks:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, rose)}");

        Assert.True(
            fell.Count == 0,
            $"`{Token}` places were removed — good; lower Baselines/dock-danger-keys.txt to the current counts "
            + $"(delete the line when the count reaches zero):{Environment.NewLine}{string.Join(Environment.NewLine, fell)}");
    }

    /// <summary>
    /// The control for the test above. "No new place" passes just as well when the scanner finds nothing at all, so the
    /// scan must be shown to see the places the baseline names — otherwise the ratchet could be empty and green.
    /// </summary>
    [Fact]
    public void TheScan_FindsEveryPlaceTheBaselineNames()
    {
        var baseline = LoadBaseline();
        var actual = CurrentUses();

        Assert.NotEmpty(baseline);
        Assert.NotEmpty(actual);
        Assert.All(baseline.Keys, k => Assert.True(File.Exists(Path.Combine(Root, k.Replace('/', Path.DirectorySeparatorChar))), $"{k} is in the baseline but is not a file"));
        Assert.Equal(baseline.Sum(kv => kv.Value), actual.Sum(kv => kv.Value));
    }

    /// <summary>
    /// An exemption nobody uses is a hole that looks like a reason. If the dock or the confirmation component stops naming
    /// the kind, its exemption is stale and must go; if the file disappears, the same.
    /// </summary>
    [Fact]
    public void EveryExemption_StillNamesTheKind()
    {
        foreach (var exempt in RendererFiles.Concat(ConfirmationComponentFiles))
        {
            var path = Path.Combine(Root, exempt.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(path), $"{exempt} is exempt but is not a file — remove it from RendererFiles / ConfirmationComponentFiles.");
            Assert.True(
                CountUses(File.ReadAllText(path)) > 0,
                $"{exempt} is exempt but no longer names {Token} — remove it from RendererFiles / ConfirmationComponentFiles.");
        }
    }

    [Fact]
    public void AProseMentionOfTheKind_IsNotAUse()
    {
        var text = """
            // a danger key takes DockKeyKind.Danger and the cancel glyph
            /* DockKeyKind.Danger in a block comment */
            @* DockKeyKind.Danger in a razor comment *@
            var keys = new List<DockKey>();
            """;

        Assert.Equal(0, CountUses(text));
    }

    [Fact]
    public void RealUses_AreStillCounted()
    {
        var text = """
            keys.Add(_asking
                ? new DockKey("a", "check", cb, DockKeyKind.Danger, Enabled: true)
                : new DockKey("b", "cancel", cb, DockKeyKind.Danger));
            var other = MyDockKeyKind.Danger;
            """;

        // `MyDockKeyKind.Danger` is another type, not this one.
        Assert.Equal(2, CountUses(text));
    }

    private static int CountUses(string text)
    {
        var code = LineComments.Replace(BlockComments.Replace(text, string.Empty), string.Empty);
        return Use.Matches(code).Count;
    }

    private static SortedDictionary<string, int> CurrentUses()
    {
        var actual = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var file in SourceFiles())
        {
            var relative = ToRelative(file);
            if (ConfirmationComponentFiles.Contains(relative) || RendererFiles.Contains(relative))
                continue;

            var n = CountUses(File.ReadAllText(file));
            if (n > 0)
                actual[relative] = n;
        }

        return actual;
    }

    private static IEnumerable<string> SourceFiles() =>
        Directory.EnumerateFiles(WebRoot, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    private static Dictionary<string, int> LoadBaseline()
    {
        var path = Path.Combine(Root, "tests", "Architecture", "FlowOS.Tests.Architecture", "Web", "Baselines", "dock-danger-keys.txt");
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

    private static string ToRelative(string file) =>
        file[(Root.Length + 1)..].Replace(Path.DirectorySeparatorChar, '/');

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

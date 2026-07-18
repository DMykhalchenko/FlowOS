using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #2991 (epic #2986), guarding the invariant #2973's own fix comment states: <i>"a field added to the OR
/// must be added here in the same change."</i>
///
/// <para>FeedPage's <c>DetailOpen</c> is a disjunction over fourteen selection fields, and
/// <c>ClearSelection()</c> must reset every one of them. When <c>_selectedClient</c> was left out, the
/// consequence was not that one card closed badly — an open client card <b>pinned the whole detail pane
/// open for the rest of the circuit</b>, taking down every sheet opened after it. «Назад» did nothing,
/// for everything.</para>
///
/// <para>That shape is why a single-render component test could not see it: the first touch renders
/// perfectly. It takes a second interaction, and there are fourteen fields to forget — so rather than
/// write fourteen behavioural tests and hope the fifteenth field arrives with one, this reads the two
/// lists and compares them. It is a claim about STRUCTURE, which is the one kind reading answers
/// completely.</para>
/// </summary>
public sealed class DetailPaneClearSelectionGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string FeedPagePath =
        Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "Components", "Pages", "Student", "FeedPage.razor");

    private static readonly string FeedPage = File.ReadAllText(FeedPagePath);

    [Fact]
    public void ClearSelection_ResetsEveryFieldTheDetailPaneOpensOn()
    {
        var opensOn = DetailOpenFields();
        var cleared = ClearedFields();

        Assert.NotEmpty(opensOn);

        var forgotten = opensOn.Except(cleared, StringComparer.Ordinal).OrderBy(f => f, StringComparer.Ordinal).ToArray();

        Assert.True(forgotten.Length == 0,
            "DetailOpen opens the detail pane on these fields, but ClearSelection never resets them — so "
          + "once set, the pane stays open for the rest of the circuit and every sheet opened afterwards "
          + "cannot be closed either (#2973):\n  " + string.Join("\n  ", forgotten));
    }

    // The reverse direction is not a defect, but it is always a mistake of some kind: either the field
    // belongs in DetailOpen and the pane is failing to open for it, or it does not belong in
    // ClearSelection at all. Cheap to state, and it keeps the two lists honest in both directions.
    [Fact]
    public void ClearSelection_ResetsNothingTheDetailPaneDoesNotOpenOn()
    {
        var stray = ClearedFields()
            .Except(DetailOpenFields(), StringComparer.Ordinal)
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToArray();

        Assert.True(stray.Length == 0,
            "ClearSelection resets fields DetailOpen never consults. Either they belong in the disjunction "
          + "(and the pane is not opening when it should), or they do not belong here:\n  "
          + string.Join("\n  ", stray));
    }

    private static IReadOnlyCollection<string> DetailOpenFields()
    {
        var match = Regex.Match(FeedPage, @"DetailOpen=""@\((?<expr>[^""]+)\)""");
        Assert.True(match.Success, $"Could not find the DetailOpen expression in {FeedPagePath}. "
                                 + "If the pane's open-state moved, this guard must move with it.");

        return [.. Regex.Matches(match.Groups["expr"].Value, @"_[A-Za-z0-9_]+")
            .Select(m => m.Value)
            .Distinct(StringComparer.Ordinal)];
    }

    private static IReadOnlyCollection<string> ClearedFields()
    {
        var body = Regex.Match(FeedPage, @"private void ClearSelection\(\)\s*\{(?<body>[^}]*)\}");
        Assert.True(body.Success, $"Could not find ClearSelection() in {FeedPagePath}.");

        // Assignments only — a mention inside a comment must not count as clearing anything, which is
        // exactly the sort of near-miss that makes a guard quietly useless.
        return [.. Regex.Matches(body.Groups["body"].Value, @"^\s*(?<field>_[A-Za-z0-9_]+)\s*=\s*(null|false)\s*;",
                RegexOptions.Multiline)
            .Select(m => m.Groups["field"].Value)
            .Distinct(StringComparer.Ordinal)];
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

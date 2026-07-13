using System.Text.Json;

namespace FlowOS.Tests.Architecture.Docs;

/// <summary>
/// #2313 — the guard on the label manifest (<c>.github/labels.json</c>), which is the source of truth for
/// every label on the repository.
///
/// The defect it exists to prevent is not "an untidy label list". It is that <c>IssueFieldValueInferrer</c>
/// matches labels by EXACT EQUALITY, so <c>"status: ready"</c> — one space away from <c>"status:ready"</c> —
/// is not a weaker signal to every tool that reads labels. It is NO signal, silently, and it looks correct
/// in the GitHub UI. Two issues carried exactly that label and no inference ever saw them.
///
/// So the collision test below is the load-bearing one: two canonical labels may never normalise to the same
/// key once whitespace is stripped. The rest keeps the manifest honest — a retired label's replacement must
/// be a label that exists, and the taxonomy doc must name the same set the manifest declares, so the document
/// people read and the file the reconcile script obeys cannot drift apart.
/// </summary>
public sealed class LabelTaxonomyGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string ManifestPath = Path.Combine(RepoRoot, ".github", "labels.json");
    private static readonly string DocPath =
        Path.Combine(RepoRoot, "docs", "process", "project-management", "label-taxonomy.md");

    private static readonly Manifest Labels = Load();

    // The key a label collapses to for a reader that doesn't happen to be an exact-match one: case-folded,
    // whitespace gone. "status: ready" and "status:ready" are the same key — and that is the bug.
    private static string Key(string name) =>
        new string(name.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToLowerInvariant();

    [Fact]
    public void NoTwoCanonicalLabels_CollapseToTheSameKey()
    {
        var collisions = Labels.Canonical
            .GroupBy(l => Key(l.Name))
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(l => $"'{l.Name}'"))}")
            .ToList();

        Assert.True(collisions.Count == 0,
            "Two canonical labels are the same label to anything that strips whitespace, and different labels "
            + "to the exact-match reads that actually run. Retire one." + Environment.NewLine
            + string.Join(Environment.NewLine, collisions));
    }

    [Fact]
    public void NoLabel_IsBothCanonicalAndRetired()
    {
        var both = Labels.Canonical.Select(l => l.Name)
            .Intersect(Labels.Retired.Select(l => l.Name))
            .ToList();

        Assert.True(both.Count == 0,
            "A label cannot be both kept and deleted: " + string.Join(", ", both));
    }

    [Fact]
    public void EveryRetiredLabel_MigratesToALabelThatExists()
    {
        var canonical = Labels.Canonical.Select(l => l.Name).ToHashSet(StringComparer.Ordinal);

        var dangling = Labels.Retired
            .Where(l => !string.IsNullOrEmpty(l.ReplaceWith) && !canonical.Contains(l.ReplaceWith!))
            .Select(l => $"'{l.Name}' → '{l.ReplaceWith}'")
            .ToList();

        Assert.True(dangling.Count == 0,
            "labels-reconcile.ps1 would move open issues onto a label that does not exist:" + Environment.NewLine
            + string.Join(Environment.NewLine, dangling));
    }

    [Fact]
    public void EveryRetiredLabel_StatesWhy()
    {
        var silent = Labels.Retired.Where(l => string.IsNullOrWhiteSpace(l.Reason)).Select(l => l.Name).ToList();

        Assert.True(silent.Count == 0,
            "Deleting a label deletes it from every issue that carried it. Say why: "
            + string.Join(", ", silent));
    }

    // The doc is what a human reads; the manifest is what the script obeys. If they can disagree, the doc
    // becomes a description of a taxonomy that no longer exists — which is how this drift started.
    [Fact]
    public void TheTaxonomyDoc_NamesEveryCanonicalLabel_AndNoRetiredOne()
    {
        var doc = File.ReadAllText(DocPath);

        var missing = Labels.Canonical
            .Where(l => !doc.Contains($"`{l.Name}`", StringComparison.Ordinal))
            .Select(l => l.Name)
            .ToList();

        var resurrected = Labels.Retired
            .Where(l => doc.Contains($"`{l.Name}`", StringComparison.Ordinal))
            .Select(l => l.Name)
            .ToList();

        Assert.True(missing.Count == 0 && resurrected.Count == 0,
            $"docs/process/project-management/label-taxonomy.md disagrees with .github/labels.json."
            + (missing.Count > 0 ? $"{Environment.NewLine}Canonical but undocumented: {string.Join(", ", missing)}" : string.Empty)
            + (resurrected.Count > 0 ? $"{Environment.NewLine}Retired but still documented: {string.Join(", ", resurrected)}" : string.Empty));
    }

    private static Manifest Load()
    {
        var json = File.ReadAllText(ManifestPath);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var canonical = root.GetProperty("canonical").EnumerateArray()
            .Select(e => new CanonicalLabel(
                e.GetProperty("name").GetString()!,
                e.GetProperty("color").GetString()!,
                e.GetProperty("description").GetString()!))
            .ToList();

        var retired = root.GetProperty("retired").EnumerateArray()
            .Select(e => new RetiredLabel(
                e.GetProperty("name").GetString()!,
                e.GetProperty("replaceWith").ValueKind == JsonValueKind.Null
                    ? null
                    : e.GetProperty("replaceWith").GetString(),
                e.GetProperty("reason").GetString()!))
            .ToList();

        return new Manifest(canonical, retired);
    }

    private sealed record Manifest(IReadOnlyList<CanonicalLabel> Canonical, IReadOnlyList<RetiredLabel> Retired);

    private sealed record CanonicalLabel(string Name, string Color, string Description);

    private sealed record RetiredLabel(string Name, string? ReplaceWith, string Reason);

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

using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Docs;

/// <summary>
/// Doc-lint guard (#2302): a DEC-NNN id must resolve to exactly one decision. DEC ids are
/// hand-allocated by grepping decision-log.md for the next free number, which let two PRs one day
/// apart both mint "DEC-067" — decision-log.md's own registered payments decision, and an
/// independently-declared "## 7. Proposed DEC-067" section inside
/// governance-transfer-trigger-blueprint.md. This guard enforces the fix's own principle
/// ("decision-log.md is the registry; a proposing doc references a reserved id, never mints one
/// elsewhere"): the registry's exact `## DEC-NNN` heading format must never appear duplicated
/// within decision-log.md, and must never appear verbatim in any OTHER doc at all.
/// </summary>
public sealed class DecisionLogIdGuardTests
{
    private static readonly string DocsRoot = Path.Combine(FindRepoRoot(), "docs");
    private static readonly string DecisionLogPath = Path.Combine(DocsRoot, "domain", "decision-log.md");

    // The registry's own heading shape: a bare "## DEC-<digits>" line, nothing else on it.
    private static readonly Regex DecHeading = new(@"^## (DEC-\d+)\s*$", RegexOptions.Multiline);

    [Fact]
    public void EveryDecId_IsRegisteredExactlyOnce_InDecisionLog()
    {
        var text = File.ReadAllText(DecisionLogPath);
        var duplicates = DecHeading.Matches(text)
            .Select(m => m.Groups[1].Value)
            .GroupBy(id => id)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key} appears {g.Count()} times")
            .ToList();

        Assert.True(duplicates.Count == 0,
            $"decision-log.md registers the same DEC id more than once (a doc guard cannot tell which title is authoritative):"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, duplicates)}");
    }

    [Fact]
    public void NoDecIdHeading_IsMintedOutsideDecisionLog()
    {
        var offenders = new List<string>();
        foreach (var md in Directory.EnumerateFiles(DocsRoot, "*.md", SearchOption.AllDirectories))
        {
            if (string.Equals(md, DecisionLogPath, StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (Match m in DecHeading.Matches(File.ReadAllText(md)))
                offenders.Add($"{Path.GetRelativePath(FindRepoRoot(), md).Replace('\\', '/')} declares a `## {m.Groups[1].Value}` heading");
        }

        Assert.True(offenders.Count == 0,
            $"A doc outside decision-log.md declared the registry's own '## DEC-NNN' heading shape -- "
            + $"exactly the pattern that collided DEC-067 between the payments decision and the "
            + $"governance-transfer blueprint. Reference the registered id instead of minting a new one:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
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

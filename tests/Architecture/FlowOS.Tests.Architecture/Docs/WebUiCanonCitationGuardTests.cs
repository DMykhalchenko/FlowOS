using FlowOS.Tests.Architecture.Web;
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Docs;

/// <summary>
/// Doc-lint guard (#2470): two sweeps (#2449, #2460) hand-removed 69 stale Discrepancy claims from
/// docs/ui specs in one session — expensive, and it fixed the symptom (stale claims), not the
/// mechanism that produces them. A Discrepancy bullet is a claim about code at a point in time; it
/// cannot be mechanically re-checked without a citation to what it is about.
///
/// Going forward, a bullet that opts into the `verified: &lt;date-or-sha&gt;` stamp (docs/ui/README.md
/// § "Discrepancy bullets — cite, and stamp when you do") MUST also carry a backtick-quoted source
/// citation. Pre-existing bullets without a stamp are NOT retroactively required to cite anything —
/// retrofitting all ~330 existing bullets across docs/ui would be exactly the expensive manual sweep
/// this guard exists to stop needing. The stamp is opt-in per bullet; only a stamped bullet is asked
/// to also be checkable.
/// </summary>
public sealed class WebUiCanonCitationGuardTests
{
    private static readonly string DocsUiRoot = Path.Combine(FindRepoRoot(), "docs", "ui");

    // A Discrepancies/backlog section runs from its own "## " heading to the next "## " heading (or EOF).
    private static readonly Regex DiscrepanciesSection =
        new(@"^##\s*Discrepancies.*?$(?<body>.*?)(?=^##\s|\z)", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.Compiled);

    // A top-level bullet: a line starting "- ", plus any indented/continuation lines that follow
    // before the next top-level bullet or the section ends.
    private static readonly Regex Bullet =
        new(@"^-\s.+(?:\n(?!-\s).+)*", RegexOptions.Multiline | RegexOptions.Compiled);

    private static readonly Regex VerifiedStamp =
        new(@"verified:\s*(\d{4}-\d{2}-\d{2}|[0-9a-f]{7,40})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // A citation: a backtick-quoted token naming a source file (optionally with :line), e.g.
    // `EventDetail.razor.css:150` or `src/Web/FlowOS.Web/Components/Shared/EventDetail.razor.css`.
    private static readonly Regex Citation =
        new(@"`[^`]*\.(cs|razor|css)(:\d+)?`", RegexOptions.Compiled);

    [Fact]
    public void StampedDiscrepancyBullets_CarryASourceCitation()
    {
        var offenders = new List<string>();

        foreach (var specPath in WebSources.Enumerate(DocsUiRoot, "spec.md", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(specPath);
            var section = DiscrepanciesSection.Match(text);
            if (!section.Success)
                continue;

            foreach (Match bullet in Bullet.Matches(section.Groups["body"].Value))
            {
                var content = bullet.Value;
                if (VerifiedStamp.IsMatch(content) && !Citation.IsMatch(content))
                {
                    var relative = WebSources.Relative(FindRepoRoot(), specPath).Replace('\\', '/');
                    var preview = content.Length > 80 ? content[..80] + "…" : content;
                    offenders.Add($"{relative}: \"{preview.Replace('\n', ' ')}\"");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            "These Discrepancy bullets carry a 'verified:' stamp but no backtick-quoted source citation " +
            "(`File.cs:123`/.razor/.css) — a stamp without a citation cannot be mechanically re-checked " +
            $"(#2470, docs/ui/README.md):{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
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

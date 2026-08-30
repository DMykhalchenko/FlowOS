using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Docs;

/// <summary>
/// #4710: docs/architecture/eventing.md — position #1 in AGENTS.md's source-of-truth hierarchy —
/// named Wolverine as the canonical application messaging mechanism while `src/` has zero Wolverine
/// references. A reader following the documented hierarchy correctly arrived at a description of a
/// library the codebase does not contain; the actual mechanism is the transactional outbox
/// (ADR-0015 / domain-event-outbox.md). This guard pins both halves of the fix: the fact (no
/// Wolverine in `src/`) and the specific doc claim that went stale (present-tense "is the canonical"
/// in eventing.md, the file the issue named).
/// </summary>
public sealed class WolverineCanonicalClaimGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string SrcRoot = Path.Combine(RepoRoot, "src");
    private static readonly string EventingDocPath = Path.Combine(RepoRoot, "docs", "architecture", "eventing.md");

    private static readonly Regex CanonicalClaim =
        new(@"Wolverine\s+is\s+the\s+canonical", RegexOptions.IgnoreCase);

    [Fact]
    public void NoWolverineReferenceExistsInSrc()
    {
        var offenders = Directory
            .EnumerateFiles(SrcRoot, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                || f.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
                || f.EndsWith(".razor", StringComparison.OrdinalIgnoreCase))
            .Where(f => File.ReadAllText(f).Contains("Wolverine", StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(RepoRoot, f).Replace('\\', '/'))
            .ToList();

        Assert.True(offenders.Count == 0,
            "Wolverine was never adopted (#4710) -- a reference appearing in src/ means either Wolverine "
            + "was actually added (update ADR-0003/eventing.md/domain-event-outbox.md to describe it, and "
            + $"relax this guard) or a stray reference was reintroduced by mistake:{Environment.NewLine}"
            + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void EventingDoc_DoesNotClaimWolverineIsCanonical()
    {
        var text = File.ReadAllText(EventingDocPath);
        var match = CanonicalClaim.Match(text);

        Assert.False(match.Success,
            "docs/architecture/eventing.md re-introduced the exact present-tense claim #4710 fixed "
            + "(\"Wolverine is the canonical ...\") while src/ has no Wolverine references. If Wolverine "
            + "genuinely became the mechanism, update ADR-0003 and domain-event-outbox.md's cross-reference "
            + "note too, not just this file.");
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

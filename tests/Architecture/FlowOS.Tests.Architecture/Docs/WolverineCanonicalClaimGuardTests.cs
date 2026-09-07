namespace FlowOS.Tests.Architecture.Docs;

/// <summary>
/// #4710: docs/architecture/eventing.md — position #1 in AGENTS.md's source-of-truth hierarchy —
/// named Wolverine as the canonical application messaging mechanism while `src/` has zero Wolverine
/// references. A reader following the documented hierarchy correctly arrived at a description of a
/// library the codebase does not contain; the actual mechanism is the transactional outbox
/// (ADR-0015 / domain-event-outbox.md).
/// </summary>
/// <remarks>
/// <para><b>#4747 replaced the doc half of this guard, because pinning ONE FILE and ONE PHRASING was
/// the wrong shape and this repository proved it.</b> The original test asserted that
/// <c>eventing.md</c> — the file the issue happened to name — never regains the exact string
/// "Wolverine is the canonical". Four other docs carried the same stale dependency the whole time,
/// and one of them, <c>integration-guidelines.md</c>, carried the guard's <b>exact regex</b>
/// ("Wolverine is the canonical messaging runtime") in a file it did not look at. A guard that
/// matches the instance it was written for reports green while the class is untouched.</para>
///
/// <para>So the invariant is now stated over the whole corpus and the other way round: Wolverine may
/// appear in <c>docs/</c> ONLY in the places that record it was never adopted — the superseded ADR,
/// the two index rows that point at that ADR by filename, and the corrective notes. Anywhere else is
/// a reintroduction. That is checkable without judgement about wording, which is the property the
/// regex lacked: a doc can present a stale dependency in a hundred phrasings and only one of them
/// was pinned.</para>
/// </remarks>
public sealed class WolverineCanonicalClaimGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string SrcRoot = Path.Combine(RepoRoot, "src");
    private static readonly string DocsRoot = Path.Combine(RepoRoot, "docs");

    /// <summary>The only places in `docs/` where the word may appear, each because it RECORDS the
    /// non-adoption rather than asserting the dependency. Every entry is a deliberate mention, so a
    /// file leaving this list is as much a finding as a file that should have joined it — an
    /// allowlist nobody prunes is how the corrective notes themselves could rot away unnoticed.</summary>
    private static readonly Dictionary<string, string> HistoricalMentions = new(StringComparer.Ordinal)
    {
        ["docs/adr/0003-use-wolverine-for-application-messaging.md"] = "the superseded decision itself",
        ["docs/adr/README.md"] = "the ADR index row marking 0003 superseded",
        ["docs/trace-map.md"] = "the trace row naming that ADR's file",
        ["docs/architecture/eventing.md"] = "#4710's corrective note",
        ["docs/architecture/domain-event-outbox.md"] = "the cross-reference to that note",
        ["docs/architecture/stack.md"] = "#4747's corrective note",
        ["docs/architecture/upgrade-strategy.md"] = "#4747's corrective note",
        ["docs/architecture/integration-guidelines.md"] = "#4747's corrective note",
        ["docs/domain/first-vertical-slice.md"] = "#4747's corrective note and the struck OQ-003 assumption",
    };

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
    public void NoDocPresentsWolverineAsADependency_OutsideTheRecordOfItsNonAdoption()
    {
        var unexpected = MentioningDocs()
            .Where(doc => !HistoricalMentions.ContainsKey(doc))
            .ToList();

        Assert.True(unexpected.Count == 0,
            "These docs mention Wolverine, which `src/` does not contain (ADR-0003, superseded by "
            + "ADR-0015). Either the mention presents a dependency that does not exist — correct it to "
            + "the transactional outbox, as #4710 and #4747 did — or it is a deliberate record of the "
            + "non-adoption, in which case add it to HistoricalMentions with the reason:"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, unexpected)}");
    }

    /// The allowlist's own control, and the half that makes the test above mean something. Without
    /// it, deleting every corrective note would turn this suite green — an allowlist entry whose file
    /// no longer mentions Wolverine is a note that was removed, and the note is the only thing
    /// standing between the next reader and the same wrong conclusion.
    [Fact]
    public void EveryAllowlistedDoc_StillCarriesItsRecordOfTheNonAdoption()
    {
        var mentioning = MentioningDocs().ToHashSet(StringComparer.Ordinal);

        var silent = HistoricalMentions
            .Where(entry => !mentioning.Contains(entry.Key))
            .Select(entry => $"{entry.Key} — was {entry.Value}")
            .ToList();

        Assert.True(silent.Count == 0,
            "These docs are allowlisted as recording that Wolverine was never adopted, but no longer "
            + "mention it — the note was deleted, or the file moved. Restore the note, or drop the "
            + $"entry deliberately:{Environment.NewLine}{string.Join(Environment.NewLine, silent)}");
    }

    private static IEnumerable<string> MentioningDocs() =>
        Directory
            .EnumerateFiles(DocsRoot, "*.md", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("Wolverine", StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(RepoRoot, f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal);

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

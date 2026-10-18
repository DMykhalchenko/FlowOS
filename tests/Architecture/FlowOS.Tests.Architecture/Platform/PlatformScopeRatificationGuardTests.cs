using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Tests.Architecture.Platform;

/// <summary>
/// #5104 / DEC-115 — the fourth scope shape, the one no other guard can see.
///
/// Three scopes announce themselves with a marker and are each held to it by a scan:
/// <see cref="ITenantOwned"/>, <see cref="IPlatformOwned"/> (<see cref="PlatformScopeInvariantTests"/>),
/// <see cref="IPlatformGlobal"/> (<see cref="PlatformGlobalScopeTests"/>) and
/// <see cref="INullableTenantOwned"/>. A fourth shape declares NO marker and discriminates its subject
/// with a value object instead (<c>SubscriptionSubject</c>, <c>ConnectionOwner</c>). To a compiler and
/// to all three scans, such an aggregate is indistinguishable from one that simply FORGOT tenancy —
/// which is how <c>Subscription</c> stayed an unrecorded exception for months while AGENTS.md's own
/// line contradicted it.
///
/// So this guard makes the register mechanical rather than remembered: every marker-less aggregate
/// root must appear in AGENTS.md's marker-less table, every row of that table must still name a real
/// marker-less type, and every row must cite a decision that exists in the decision log. It does NOT
/// require an <see cref="IPlatformOwned"/> type to be listed anywhere — implementing the marker IS the
/// ratification (DEC-011 (only its InstructorAssignment part is DEC-031's)), and treating the list as a census of those 22 types is the reading DEC-115
/// rejected, because two of the types the list has always named do not implement it at all.
/// </summary>
public sealed class PlatformScopeRatificationGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    // The register's header row. Parsing is anchored to it rather than run over the whole file: the row
    // shape below — three columns, a backticked first cell — is not unique to this table (the *Internal
    // identifiers* table is the same shape), and a phantom row would red the build on an unrelated edit.
    private const string RegisterHeader = "| Marker-less aggregate root |";

    // A row of the marker-less register: | `Namespace…Type` | why | DEC-nnn … |
    private static readonly Regex RegisterRowRegex = new(@"^\|\s*`([^`]+)`\s*\|([^|]*)\|([^|]*)\|$");

    private static readonly Regex DecisionIdRegex = new(@"\b(DEC|ADR)-\d+\b");

    /// <summary>Aggregate roots (domain types raising domain events) that declare no scope marker.</summary>
    private static List<Type> MarkerlessAggregateRoots()
    {
        var roots = ScopeMemberScan.Implementations<IHasDomainEvents>();

        Assert.True(roots.Count > 0, "Found NO IHasDomainEvents aggregate roots to check — the scan is not "
                                   + "scanning, and this guard is passing over an empty set (#2387).");

        return roots
            .Where(t => !typeof(ITenantOwned).IsAssignableFrom(t)
                     && !typeof(IPlatformOwned).IsAssignableFrom(t)
                     && !typeof(IPlatformGlobal).IsAssignableFrom(t)
                     && !typeof(INullableTenantOwned).IsAssignableFrom(t))
            .ToList();
    }

    private static List<(string Pattern, string Decisions)> Register()
    {
        var rows = ParseRegister(File.ReadAllText(Path.Combine(RepoRoot, "AGENTS.md")));

        Assert.True(rows.Count > 0, "Parsed NO rows out of AGENTS.md's marker-less register — either the "
                                  + "table moved or this parser stopped matching it, and every assertion "
                                  + "below is then checking an empty set.");
        return rows;
    }

    [Fact]
    public void EveryMarkerlessAggregateRoot_IsNamedInTheRegister()
    {
        var register = Register();

        var unregistered = MarkerlessAggregateRoots()
            .Where(t => !register.Any(r => Matches(r.Pattern, t.FullName ?? string.Empty)))
            .ToList();

        Assert.True(
            unregistered.Count == 0,
            "The following aggregate roots declare NO scope marker (ITenantOwned, IPlatformOwned, "
            + "IPlatformGlobal, INullableTenantOwned) and are named in no row of AGENTS.md's marker-less "
            + "register. Nothing else in the build can tell them apart from an aggregate that forgot "
            + "tenancy. Either adopt the marker that fits — which needs no register row, because the "
            + "marker is the declaration — or record a DEC and add a row (AGENTS.md → Development Rules, "
            + "DEC-115):\n"
            + string.Join("\n", unregistered.Select(t => $"  - {t.FullName}")));
    }

    [Fact]
    public void EveryRegisterRow_StillNamesAMarkerlessType()
    {
        var markerless = MarkerlessAggregateRoots();

        var stale = Register()
            .Where(r => !markerless.Any(t => Matches(r.Pattern, t.FullName ?? string.Empty)))
            .Select(r => r.Pattern)
            .ToList();

        Assert.True(
            stale.Count == 0,
            "The following rows of AGENTS.md's marker-less register match no marker-less aggregate root — "
            + "the type was renamed, deleted, or has since adopted a scope marker (in which case the row "
            + "is now noise and should go). A register that names types the code no longer has is the "
            + "decay this guard exists to catch:\n"
            + string.Join("\n", stale.Select(p => $"  - {p}")));
    }

    [Fact]
    public void EveryRegisterRow_CitesADecisionThatExists()
    {
        var log = File.ReadAllText(Path.Combine(RepoRoot, "docs", "domain", "decision-log.md"));

        var problems = new List<string>();
        foreach (var (pattern, decisions) in Register())
        {
            var ids = DecisionIdRegex.Matches(decisions).Select(m => m.Value).ToList();
            if (ids.Count == 0)
            {
                problems.Add($"  - {pattern}: cites no DEC-nnn/ADR-nnn — an unratified row is exactly what "
                           + "the register is supposed to make impossible");
                continue;
            }

            problems.AddRange(
                from id in ids
                where !CitationResolves(id, log)
                select $"  - {pattern}: cites {id}, which resolves to no entry — a DEC needs a "
                     + "'## DEC-nnn' heading in docs/domain/decision-log.md, an ADR a docs/adr/nnnn-*.md file");
        }

        Assert.True(problems.Count == 0,
            "AGENTS.md's marker-less register must cite a decision that exists for every row:\n"
            + string.Join("\n", problems));
    }

    /// <summary>
    /// The completeness half of the scan's control. <c>ScopeMemberScan</c> loads <c>FlowOS.*.dll</c> from
    /// the TEST OUTPUT directory, so it sees exactly this project's reference closure — a module the
    /// Architecture project does not reference contributes zero types, and a marker-less aggregate inside
    /// it passes every assertion above in silence. The non-empty assertion cannot catch that: it proves
    /// the scan is not scanning NOTHING, not that it is scanning EVERYTHING. This one names the gap by
    /// comparing what loaded against the module domain projects that exist on disk. It matters now rather
    /// than later: DEC-114 ratifies two aggregates for a <c>DeveloperPlatform</c> module that is not yet
    /// written, and the day it is, this test is what makes it visible to the guard.
    /// </summary>
    [Fact]
    public void EveryModuleDomainProject_IsLoadedByTheScan()
    {
        var modulesRoot = Path.Combine(RepoRoot, "src", "Modules");
        var onDisk = Directory.EnumerateDirectories(modulesRoot)
            .SelectMany(module => Directory.EnumerateFiles(module, "FlowOS.Modules.*.Domain.csproj",
                SearchOption.AllDirectories))
            .Select(csproj => Path.GetFileNameWithoutExtension(csproj))
            .ToList();

        Assert.True(onDisk.Count > 0, $"Found NO module domain projects under {modulesRoot} — this test's "
                                    + "premise no longer holds, so it is comparing against an empty set.");

        var loaded = ScopeMemberScan.FlowOsAssemblies
            .Select(a => a.GetName().Name ?? string.Empty)
            .ToHashSet(StringComparer.Ordinal);

        var missing = onDisk.Where(name => !loaded.Contains(name)).ToList();

        Assert.True(
            missing.Count == 0,
            "The following module domain assemblies exist on disk but are NOT loaded by ScopeMemberScan, "
            + "so every scope guard built on it passes over their aggregates without seeing them. Add a "
            + "ProjectReference from the Architecture test project:\n"
            + string.Join("\n", missing.Select(m => $"  - {m}")));
    }

    // Proves both parsers can answer "no" (AGENTS.md → Evidence). A row regex that matched anything, or
    // a pattern matcher that matched every type, would let every assertion above pass over a gutted table.
    [Theory]
    [InlineData("| Marker-less aggregate root | why | Ratified by |\n|---|---|---|\n| `A…B.C` | why | DEC-1 |\n", 1)]
    [InlineData("| Marker-less aggregate root | why | Ratified by |\n|---|---|---|\n| `A` | why | DEC-1 |\n| `B` | why | ADR-2 |\n", 2)]
    // A row citing nothing is still PARSED — it has to reach the citation assertion to fail there.
    [InlineData("| Marker-less aggregate root | why | Ratified by |\n|---|---|---|\n| `A` | why | none |\n", 1)]
    // The same rows without the header, and a different table of the same shape, are not the register.
    [InlineData("| `A…B.C` | why | DEC-1 |\n", 0)]
    [InlineData("| Name | What it is | Where the value lives |\n|---|---|---|\n| `FLOWOS_STAGING_HOST` | host | DEC-090 |\n", 0)]
    [InlineData("prose mentioning `Subscription` and DEC-095\n", 0)]
    [InlineData("", 0)]
    public void ParseRegister_DistinguishesRegisterRowsFromEveryOtherTableAndProse(string content, int expected) =>
        Assert.Equal(expected, ParseRegister(content).Count);

    [Theory]
    [InlineData("Platform…Subscriptions.Subscription", "FlowOS.Modules.Platform.Domain.Subscriptions.Subscription", true)]
    [InlineData("Platform…Tenants.Tenant", "FlowOS.Modules.Platform.Domain.Tenants.Tenant", true)]
    [InlineData("Subscription", "FlowOS.Modules.Platform.Domain.Subscriptions.Subscription", true)]
    [InlineData("Platform…Subscriptions.Subscription", "FlowOS.Modules.Payments.Domain.Aggregates.PaymentProviderConnection", false)]
    // Order matters: the same segments the wrong way round must NOT match.
    [InlineData("Subscriptions.Subscription…Platform", "FlowOS.Modules.Platform.Domain.Subscriptions.Subscription", false)]
    // The anchor: a row must not absorb a neighbouring type whose name merely STARTS with the row's.
    [InlineData("Platform…Subscriptions.Subscription", "FlowOS.Modules.Platform.Domain.Subscriptions.SubscriptionInvoice", false)]
    [InlineData("Subscription", "FlowOS.Modules.Platform.Domain.Subscriptions.SubscriptionPlan", false)]
    public void Matches_RequiresEverySegmentInOrder_AndAnchorsTheLast(string pattern, string fullName, bool expected) =>
        Assert.Equal(expected, Matches(pattern, fullName));

    private static List<(string Pattern, string Decisions)> ParseRegister(string content)
    {
        var lines = content.Split('\n').Select(l => l.Trim()).ToList();
        var header = lines.FindIndex(l => l.StartsWith(RegisterHeader, StringComparison.Ordinal));
        if (header < 0)
            return [];

        var rows = new List<(string, string)>();
        for (var i = header + 1; i < lines.Count && lines[i].StartsWith('|'); i++)
        {
            var match = RegisterRowRegex.Match(lines[i]);
            if (match.Success)
                rows.Add((match.Groups[1].Value.Trim(), match.Groups[3].Value));
        }

        return rows;
    }

    // The register writes an elided type name — `Platform…Subscriptions.Subscription`. Every
    // '…'-separated segment must appear in the full name, in that order, and the LAST segment must end
    // the name on a '.' boundary. Without that anchor a row absorbs its neighbours: the Subscription row
    // would match a later `Subscriptions.SubscriptionInvoice`, and an unratified marker-less aggregate
    // would pass under a row written about a different type — the failure this guard exists to prevent.
    private static bool Matches(string pattern, string fullName)
    {
        var segments = pattern.Split('…', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
            return false;

        var cursor = 0;
        for (var i = 0; i < segments.Length - 1; i++)
        {
            var at = fullName.IndexOf(segments[i], cursor, StringComparison.Ordinal);
            if (at < 0)
                return false;

            cursor = at + segments[i].Length;
        }

        var last = segments[^1];
        if (!fullName.EndsWith(last, StringComparison.Ordinal))
            return false;

        var start = fullName.Length - last.Length;
        return start >= cursor && (start == 0 || fullName[start - 1] == '.');
    }

    // A DEC lives as a heading in the log; an ADR as its own numbered file. Both are checked — an
    // unresolvable citation is the same defect whichever register it points at.
    private static bool CitationResolves(string id, string decisionLog)
    {
        if (id.StartsWith("DEC-", StringComparison.Ordinal))
            return decisionLog.Contains($"## {id}", StringComparison.Ordinal);

        var number = id["ADR-".Length..];
        var adrDirectory = Path.Combine(RepoRoot, "docs", "adr");
        return Directory.Exists(adrDirectory)
            && Directory.EnumerateFiles(adrDirectory, $"{number}-*.md").Any();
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

using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Testing;

/// <summary>
/// Regression guard for #4236: nine call sites under tests/ each constructed their own
/// <c>PostgreSqlBuilder</c> — three were identical <c>SharedPostgresContainer</c> copies that could
/// drift apart (Migrations, Payments.Domain, ContentHub), three held a container as a private field so
/// xUnit re-created one per [Fact] (ScheduleCreateEndpointTests, PaymentWebhookEndpointTests,
/// PublicSurfaceExistenceMiddlewareTests), and three more (ScenarioWorld, OutboxFixture,
/// RespawnHelperIntegrationTests) each stood up their own. Measured live while CI was running: 3-6
/// Postgres containers simultaneously.
///
/// <see cref="FlowOS.Tests.TestKit.SharedPostgresContainer"/> is now the one authored call site — its
/// <c>.WithReuse(true)</c> is what collapses every project's container request onto the SAME physical
/// container, but that collapse depends on every caller going through it: a second raw
/// <c>new PostgreSqlBuilder(...)</c> anywhere else defeats it silently, because it still compiles, still
/// passes its own tests, and only shows up as "the container count crept back up" days or weeks later
/// with no diff to point at. This guard makes that the day it is written, not the day someone notices.
///
/// Text-scanned (not `Assembly.GetTypes()`) because the hazard is source calling the Testcontainers API
/// directly, not a runtime type shape — same reasoning as <c>LicenseHeaderBoundaryGuardTests</c>.
///
/// Stated limit: this matches one authoring pattern — <c>new PostgreSqlBuilder(</c> — literally in
/// source. A container built through an indirection this regex cannot see (a reflection-built builder,
/// a helper method that returns one from a different token sequence, a different Testcontainers module
/// entirely) is out of scope by construction, not silently passed. That trade-off is deliberate: the
/// nine sites this guard was written against all used the plain, direct call shape, and a detector that
/// tried to cover every indirection would be as hard to trust as the problem it replaces.
/// </summary>
public sealed class PostgresContainerSiteGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    // The ONE authored call site allowed to construct a PostgreSqlBuilder directly.
    private const string SanctionedFile = "tests/FlowOS.Tests.TestKit/SharedPostgresContainer.cs";

    // This guard's own source, excluded from its own scan: its control test below carries the violation
    // SHAPE as a string literal to prove the detector fires, which is a quoted example, not a real call.
    private const string ThisFile = "tests/Architecture/FlowOS.Tests.Architecture/Testing/PostgresContainerSiteGuardTests.cs";

    // Every site found and migrated in #4236. EMPTY, and it stays that way — a new container-creation
    // need belongs in a SharedPostgresContainer caller (EnsureDatabaseAsync + GetConnectionString), not
    // in a fresh "new PostgreSqlBuilder(". Do not add a name back without migrating the class it names.
    private static readonly HashSet<string> NotYetMigrated = new(StringComparer.Ordinal);

    private static readonly Regex ContainerCreation = new(
        @"new\s+PostgreSqlBuilder\s*\(", RegexOptions.Compiled);

    [Fact]
    public void OnlyTheSanctionedFixtureConstructsAPostgreSqlBuilderDirectly()
    {
        var offenders = new List<string>();

        foreach (var relative in TestSourceFiles())
        {
            if (string.Equals(relative, SanctionedFile, StringComparison.Ordinal)) continue;
            if (string.Equals(relative, ThisFile, StringComparison.Ordinal)) continue;
            if (NotYetMigrated.Contains(relative)) continue;

            if (ContainerCreation.IsMatch(File.ReadAllText(Path.Combine(RepoRoot, relative))))
                offenders.Add(relative);
        }

        Assert.True(
            offenders.Count == 0,
            "These files construct their own PostgreSqlBuilder instead of going through " +
            "FlowOS.Tests.TestKit.SharedPostgresContainer (#4236) — a second container-creation site " +
            "defeats the reuse collapse to one physical Postgres container per test run:\n  "
            + string.Join("\n  ", offenders)
            + "\nRemediation: hold a SharedPostgresContainer field, call EnsureDatabaseAsync(name) for a " +
            "fresh isolated database on it, and GetConnectionString(name) for the connection string.");
    }

    // DORMANT while the allowlist is empty — with no names on it this can never fail, so do not read it
    // as live protection. It guards the one thing the check above cannot: a name left on the list after
    // its file was renamed or deleted, which would silently exempt nothing while looking like it exempts
    // something. It wakes up only if a name is ever added back, which the rule above forbids.
    [Fact]
    public void NotYetMigratedAllowlist_HasNoStaleEntries()
    {
        var known = TestSourceFiles().ToHashSet(StringComparer.Ordinal);
        var stale = NotYetMigrated.Where(f => !known.Contains(f)).ToArray();

        Assert.True(
            stale.Length == 0,
            $"Allowlist entries no longer match any file under tests/ (renamed, removed, or migrated — " +
            $"drop them from NotYetMigrated): {string.Join(", ", stale)}");
    }

    // A detector that has never answered "yes" is not evidence it can (AGENTS.md → Evidence) — this
    // proves ContainerCreation actually matches the violation shape, and that the sanctioned file's own
    // real call site is exactly what it matches (i.e. the exemption above is excluding a real hit, not a
    // no-op on a pattern that never fires).
    [Fact]
    public void Control_ARawPostgreSqlBuilderCall_IsDetected()
    {
        Assert.Matches(ContainerCreation, "var x = new PostgreSqlBuilder(\"postgres:16-alpine\").Build();");
        Assert.True(ContainerCreation.IsMatch(File.ReadAllText(Path.Combine(RepoRoot, SanctionedFile))),
            "the sanctioned fixture itself must contain the exact shape this guard looks for, or the " +
            "exemption above would be excluding nothing and the guard would be untested against a real file");
    }

    [Fact]
    public void Control_UnrelatedPostgresCodeIsNotFlagged()
    {
        Assert.DoesNotMatch(ContainerCreation, "var cs = postgres.GetConnectionString();");
    }

    private static IEnumerable<string> TestSourceFiles() =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot, "tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoRoot, f).Replace('\\', '/'));

    private static string FindRepoRoot()
    {
        // Honour REPO_ROOT first: under the CI container's --artifacts-path the test binaries live
        // outside the source tree, so walking up from BaseDirectory can't find FlowOS.sln (#918).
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

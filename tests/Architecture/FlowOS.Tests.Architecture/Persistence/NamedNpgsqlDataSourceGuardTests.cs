// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Persistence;

// net11 task D-2 (#11858): a context registered from a connection string gets the named, shared data source (FlowOsNpgsql), so the pool.name of its metrics is
// set on purpose. A bare UseNpgsql(connectionString) under src/ would put an unnamed pool back. The design-time factories (localhost, migrations only) are not registrations.
public sealed class NamedNpgsqlDataSourceGuardTests
{
    private static readonly Regex PostgresImage = new(@"(?<![A-Za-z/])postgres:(\d+)", RegexOptions.CultureInvariant);

    private static readonly Regex Bare = new(@"UseNpgsql\(\s*(connectionString|configuration\.GetConnectionString)", RegexOptions.CultureInvariant);

    [Fact]
    public void NoContextIsRegisteredFromABareConnectionString()
    {
        var src = Path.Combine(FindRepoRoot(), "src");
        var offenders = Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}"))
            .Where(f => !f.EndsWith("Factory.cs", StringComparison.Ordinal))
            .Where(f => Bare.IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(src, f))
            .ToList();

        Assert.Empty(offenders);
    }

    // Npgsql 11 removed the key; a string or a builder that still sets it fails to compile or to connect there.
    [Fact]
    public void NoSourceOrSettingNamesTheRemovedMultiplexingKey()
    {
        var src = Path.Combine(FindRepoRoot(), "src");
        var offenders = Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || Path.GetFileName(f).StartsWith("appsettings", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f).Contains("Multiplexing", StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(src, f))
            .ToList();

        Assert.Empty(offenders);
    }

    // Npgsql EF 11 assumes PostgreSQL 16 when nothing says otherwise (it was 14): the images this repository starts must not be older, or a query the provider
    // now writes for 16 meets a server that does not know it. The stands' own compose files are flowos-ops's and are read there (Д4 of the inventory).
    [Fact]
    public void EveryPostgresImageThisRepositoryStartsIsSixteenOrNewer()
    {
        var root = FindRepoRoot();
        var files = new[] { Path.Combine(root, "compose.yaml"), Path.Combine(root, "tests", "FlowOS.Tests.TestKit", "SharedPostgresContainer.cs") };
        var versions = files
            .SelectMany(f => PostgresImage.Matches(File.ReadAllText(f)).Select(m => (File: Path.GetFileName(f), Major: int.Parse(m.Groups[1].Value))))
            .ToList();

        Assert.NotEmpty(versions);
        Assert.All(versions, v => Assert.True(v.Major >= 16, $"{v.File} starts postgres:{v.Major}"));
        Assert.Matches(PostgresImage, "image: postgres:16-alpine");
        Assert.DoesNotMatch(PostgresImage, "image: redis:7");
    }

    // A context built from a data source reports a connection string WITHOUT the password, so a raw NpgsqlConnection opened from
    // Database.GetConnectionString() fails to authenticate (staging, 2026-12-21: the migration backfill crashed the start). Use the context's own connection.
    [Fact]
    public void NoSourceOpensARawConnectionFromAContextsConnectionString()
    {
        var offenders = Directory.EnumerateFiles(Path.Combine(FindRepoRoot(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.EndsWith("Factory.cs", StringComparison.Ordinal))
            .Where(f => File.ReadAllText(f).Contains("Database.GetConnectionString()", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(FindRepoRoot(), f))
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void TheDetector_SeesABareRegistration_AndNotTheNamedOne()
    {
        Assert.Matches(Bare, "options.UseNpgsql(connectionString, npgsql => x)");
        Assert.DoesNotMatch(Bare, "options.UseNpgsql(FlowOs.FlowOsNpgsql.DataSource(connectionString), npgsql => x)");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test binaries.");
    }
}

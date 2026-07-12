using System.Reflection;
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Platform;

// Every DbContext must pin its migrations-history table EXPLICITLY (#2560).
//
// Left implicit, the history table's schema follows the model's DEFAULT schema — which an entity
// mapping elsewhere in the model is enough to change. Mapping the outbox into a new `flowos` schema
// (#2549) moved twelve contexts' history tables to a table that was EMPTY, so each concluded that no
// migration had ever been applied and began replaying from the first, on top of tables that already
// existed. Staging crash-looped: 67 crashes in two minutes, `42P07 … already exists`, and the same
// would have happened to production.
//
// Nothing in the compiler, the model, or the test suite noticed. The only thing that can is a rule
// that says: the location of a context's history is a DEPLOYMENT CONTRACT, and it must be written
// down, not inferred.
public sealed class MigrationHistoryPinnedGuardTests
{
    private static readonly Regex AddDbContext = new(@"AddDbContext<(\w+)>", RegexOptions.Compiled);

    [Fact]
    public void EveryDbContextRegistration_PinsItsMigrationsHistoryTable()
    {
        var root = RepositoryRoot();
        var registrations = Directory
            .GetFiles(Path.Combine(root, "src", "Modules"), "*InfrastructureExtensions.cs", SearchOption.AllDirectories)
            .ToList();

        Assert.NotEmpty(registrations);

        var offenders = registrations
            .Select(path => (path, text: File.ReadAllText(path)))
            .Where(f => AddDbContext.IsMatch(f.text))
            .Where(f => !f.text.Contains("MigrationsHistoryTable", StringComparison.Ordinal))
            .Select(f => Path.GetFileName(f.path))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These DbContext registrations do not pin MigrationsHistoryTable, so the schema their "
            + "migration history lives in is decided by wherever an unrelated entity happens to be "
            + "mapped — and moving it makes the context replay every migration from scratch (#2560): "
            + string.Join(", ", offenders));
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}

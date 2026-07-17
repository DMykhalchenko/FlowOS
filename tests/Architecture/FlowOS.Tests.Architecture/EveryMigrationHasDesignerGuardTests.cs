namespace FlowOS.Tests.Architecture;

// #2935 — a migration whose `.Designer.cs` is missing is INVISIBLE to EF Core, and silently so.
//
// The `[Migration("<id>")]` and `[DbContext(typeof(...))]` attributes that make EF recognise a migration
// live in the generated `.Designer.cs` partial, never in the hand-editable `<id>_<Name>.cs`. So a migration
// file that ships without its Designer still COMPILES (it is just a `partial class : Migration` with an
// `Up`/`Down`), is still in source control, still reviewed — and is never enumerated, never applied, never
// recorded in `__EFMigrationsHistory`. No error anywhere.
//
// This is exactly how the Telegram bot was dead in every environment: `20260609060100_AddTelegramProcessed
// Updates` had no Designer, so `telegram.telegram_processed_updates` was never created, so every inbound
// webhook threw `42P01: relation ... does not exist` on the idempotency check BEFORE it could bind anyone —
// `/start` could never link a recipient (#2935). `20260609060000_FixIdentityBindingStatusIndex` was the
// same, silently unapplied alongside it. Two migrations, invisible for weeks, caught by nothing: the build
// was green, the app booted, the ModelSnapshot already described the missing table — so even
// `has-pending-model-changes` was clean. The only thing that could see it was "does each migration file
// have its Designer?".
//
// A diagram cannot show a missing file; a unit test of the aggregate cannot; a screenshot of a bot chat
// shows a reply, never a webhook crashing server-side. So this is a guard, not a checklist item.
public sealed class EveryMigrationHasDesignerGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void EveryMigrationFileHasItsDesignerPartial()
    {
        var srcDir = Path.Combine(RepoRoot, "src");

        var migrationsWithoutDesigner = Directory
            .EnumerateFiles(srcDir, "*.cs", SearchOption.AllDirectories)
            .Where(path => path.Replace('\\', '/').Contains("/Migrations/"))
            .Where(path => !path.EndsWith(".Designer.cs", StringComparison.Ordinal))
            .Where(path => !path.EndsWith("ModelSnapshot.cs", StringComparison.Ordinal))
            .Where(IsMigration)
            .Where(path => !File.Exists(DesignerPathFor(path)))
            .Select(path => Path.GetRelativePath(RepoRoot, path))
            .OrderBy(p => p)
            .ToList();

        Assert.True(
            migrationsWithoutDesigner.Count == 0,
            "These migration files have no `.Designer.cs` sibling, so EF Core cannot see them — they will "
            + "never be applied and will fail silently (see #2935):\n  "
            + string.Join("\n  ", migrationsWithoutDesigner));
    }

    // A migration is a non-abstract type deriving from `Migration`. Restricting to real migrations keeps the
    // guard from flagging any helper `.cs` that might live under a Migrations folder.
    private static bool IsMigration(string path)
    {
        var text = File.ReadAllText(path);
        return text.Contains(": Migration", StringComparison.Ordinal)
            && !text.Contains("abstract", StringComparison.Ordinal);
    }

    private static string DesignerPathFor(string migrationPath)
        => migrationPath[..^".cs".Length] + ".Designer.cs";

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}

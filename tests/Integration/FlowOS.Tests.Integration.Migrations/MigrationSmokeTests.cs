using Xunit;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.Compliance.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Modules.Shop.Infrastructure.Persistence;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using FlowOS.Modules.LearningPaths.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Tests.Integration.Migrations;

// flowos-ops#1067: this class already avoided per-fact container boots by giving every [Fact] its own
// logical DATABASE on one server (`Options<T>(dbName)`) rather than its own container — the pattern
// SharedPostgresContainer generalises to the rest of this project. What changes here is only WHERE that
// one server comes from: the collection fixture instead of a container field this class owned itself.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class MigrationSmokeTests(SharedPostgresContainer postgres)
{
    private DbContextOptions<T> Options<T>(string dbName) where T : DbContext
        => new DbContextOptionsBuilder<T>().UseNpgsql(postgres.GetConnectionString(dbName)).Options;

    // #6384: a database named after its module, not a fresh GUID, survives on the shared, reused
    // container (SharedPostgresContainer.WithReuse(true)) across every later CI run on the same node —
    // including runs of unrelated branches and main. A migration added on a branch, then rewritten or
    // dropped on that same branch, leaves __EFMigrationsHistory pointing at an ID that exists on no
    // branch while the column it created is still physically present, so the next run's real migration
    // (a different ID, same column) collides with 42701. GUID-suffixed + EnsureDatabaseAsync (tracked
    // and dropped in SharedPostgresContainer.DisposeAsync, #4236) gives every run a database that starts
    // empty, exactly like SharedDatabase_CrmAttendanceNotifications_AllTablesMigrated already does.
    private async Task<string> FreshDatabaseNameAsync(string module)
    {
        var dbName = $"{module}_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(dbName);
        return dbName;
    }

    private async Task<DbContextOptions<T>> MigratedOptionsAsync<T>(string module) where T : DbContext
        => new DbContextOptionsBuilder<T>().UseNpgsql(postgres.GetConnectionString(await FreshDatabaseNameAsync(module))).Options;

    private async Task<DbContextOptions<T>> MigratedOptionsWithHistoryAsync<T>(string module, string historySchema) where T : DbContext
        => new DbContextOptionsBuilder<T>()
            .UseNpgsql(postgres.GetConnectionString(await FreshDatabaseNameAsync(module)), npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", historySchema))
            .Options;

    [Fact]
    public async Task Platform_MigratesCleanly()
    {
        await using var ctx = new PlatformDbContext(await MigratedOptionsAsync<PlatformDbContext>("platform"));
        await ctx.Database.MigrateAsync();
    }

    [Fact]
    public async Task Integrations_MigratesCleanly()
    {
        await using var ctx = new IntegrationsDbContext(await MigratedOptionsAsync<IntegrationsDbContext>("integrations"));
        await ctx.Database.MigrateAsync();
    }

    [Fact]
    public async Task Scheduling_MigratesCleanly()
    {
        await using var ctx = new SchedulingDbContext(await MigratedOptionsAsync<SchedulingDbContext>("scheduling"));
        await ctx.Database.MigrateAsync();
    }

    // ADR-0010 consequence: the platform-scoped RelationshipsDbContext must migrate cleanly
    // (registered here when the FollowEdge table landed — #2187, TRC-FOLLOW-001).
    [Fact]
    public async Task Relationships_MigratesCleanly()
    {
        await using var ctx = new RelationshipsDbContext(await MigratedOptionsAsync<RelationshipsDbContext>("relationships"));
        await ctx.Database.MigrateAsync();
    }

    // #3128/#6142 — the contact-disclosure audit control must migrate cleanly, same as every other
    // module's schema.
    [Fact]
    public async Task Compliance_MigratesCleanly()
    {
        await using var ctx = new ComplianceDbContext(await MigratedOptionsAsync<ComplianceDbContext>("compliance"));
        await ctx.Database.MigrateAsync();
    }

    [Fact]
    public async Task Booking_MigratesCleanly()
    {
        await using var ctx = new BookingDbContext(await MigratedOptionsAsync<BookingDbContext>("booking"));
        await ctx.Database.MigrateAsync();
    }

    [Fact]
    public async Task CRM_MigratesCleanly()
    {
        await using var ctx = new CrmDbContext(await MigratedOptionsWithHistoryAsync<CrmDbContext>("crm", "crm"));
        await ctx.Database.MigrateAsync();
    }

    [Fact]
    public async Task Attendance_MigratesCleanly()
    {
        await using var ctx = new AttendanceDbContext(await MigratedOptionsWithHistoryAsync<AttendanceDbContext>("attendance", "attendance"));
        await ctx.Database.MigrateAsync();
    }

    [Fact]
    public async Task Notifications_MigratesCleanly()
    {
        await using var ctx = new NotificationsDbContext(await MigratedOptionsWithHistoryAsync<NotificationsDbContext>("notifications", "notifications"));
        await ctx.Database.MigrateAsync();
    }

    [Fact]
    public async Task FixedNameDatabase_CarriesPoisonedHistoryAcrossRuns_ButMigratedOptionsAsyncDoesNot()
    {
        // Regression for #6384. Run e30fe1d7 failed with Npgsql 42701 (column already exists) because
        // MigrationSmokeTests used a FIXED database name ("attendance") on the shared, reused container
        // (SharedPostgresContainer.WithReuse(true)): a migration added on a branch, then replaced by a
        // differently-named migration on the same branch, left __EFMigrationsHistory pointing at an ID
        // that exists on no branch while the column it created was still physically present — so the
        // next run's real migration (a different ID, same column) collided.
        //
        // Reproduce the mechanism directly: migrate a database, forge its history to "forget" the
        // FIRST migration under a fake ID (simulating a rewritten migration). The first migration is
        // deliberately the target rather than the last: it is the one that creates the module's base
        // tables (see the InitialSchema remarks on SharedDatabase_CrmAttendanceNotifications_
        // AllTablesMigrated above), so re-running it against a database that already has those tables
        // collides on ANY schema shape — unlike the last migration, whose current content (an AddColumn
        // today) is incidental and could one day be replaced by an idempotent operation that would let
        // the poisoned re-migration succeed silently instead of failing.
        var poisonedDbName = $"attendance_poisoned_regression_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(poisonedDbName);
        var poisonedOptions = new DbContextOptionsBuilder<AttendanceDbContext>()
            .UseNpgsql(postgres.GetConnectionString(poisonedDbName), npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "attendance"))
            .Options;

        string firstMigrationId;
        await using (var ctx = new AttendanceDbContext(poisonedOptions))
        {
            firstMigrationId = ctx.Database.GetMigrations().First();
            await ctx.Database.MigrateAsync();
        }

        await using (var conn = new NpgsqlConnection(postgres.GetConnectionString(poisonedDbName)))
        {
            await conn.OpenAsync();

            await using var delete = conn.CreateCommand();
            delete.CommandText = """DELETE FROM attendance."__EFMigrationsHistory" WHERE "MigrationId" = $1""";
            delete.Parameters.AddWithValue(firstMigrationId);
            await delete.ExecuteNonQueryAsync();

            await using var insert = conn.CreateCommand();
            insert.CommandText = """
                INSERT INTO attendance."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
                VALUES ('99999999999999_RewrittenOnABranchThatNoLongerExists', '10.0.0')
                """;
            await insert.ExecuteNonQueryAsync();
        }

        await using (var ctx = new AttendanceDbContext(poisonedOptions))
            await Assert.ThrowsAsync<PostgresException>(() => ctx.Database.MigrateAsync());

        await using var freshCtx = new AttendanceDbContext(
            await MigratedOptionsWithHistoryAsync<AttendanceDbContext>("attendance", "attendance"));
        await freshCtx.Database.MigrateAsync();
    }

    [Fact]
    public async Task SharedDatabase_CrmAttendanceNotifications_AllTablesMigrated()
    {
        // Regression for #1052: CRM, Attendance, and Notifications all share migration ID
        // "20260602192611_InitialSchema". Without schema-scoped history tables, CRM writes
        // the ID to public.__EFMigrationsHistory first; Attendance and Notifications then
        // skip their InitialSchema, leaving attendance.attendance_records and
        // notifications.notification_requests uncreated (Npgsql 42P01 at runtime).
        //
        // EnsureDatabaseAsync first (#4236) even though MigrateAsync would create it anyway —
        // creating it OUTSIDE that tracking is exactly how this GUID-suffixed database escaped
        // dispose-time cleanup and accumulated unboundedly on the shared container.
        var dbName = $"flowos_migrations_shared_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(dbName);
        var cs = postgres.GetConnectionString(dbName);

        var crmOptions = new DbContextOptionsBuilder<CrmDbContext>()
            .UseNpgsql(cs, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "crm"))
            .Options;
        var attendanceOptions = new DbContextOptionsBuilder<AttendanceDbContext>()
            .UseNpgsql(cs, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "attendance"))
            .Options;
        var notificationsOptions = new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseNpgsql(cs, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "notifications"))
            .Options;

        await using var crmCtx = new CrmDbContext(crmOptions);
        await using var attendanceCtx = new AttendanceDbContext(attendanceOptions);
        await using var notificationsCtx = new NotificationsDbContext(notificationsOptions);

        // Migrate in the same order as Program.cs
        await crmCtx.Database.MigrateAsync();
        await attendanceCtx.Database.MigrateAsync();
        await notificationsCtx.Database.MigrateAsync();

        // Verify tables exist by querying them — throws 42P01 if migration was skipped
        _ = await crmCtx.Clients.CountAsync();
        _ = await attendanceCtx.AttendanceRecords.CountAsync();
        _ = await notificationsCtx.Notifications.CountAsync();
    }

    [Fact]
    public async Task PreV1101_UpgradeFromSharedPublicHistory_MigratesWithoutCollision()
    {
        // Regression for #1104: #1101 moved CRM/Attendance/Notifications history from
        // public.__EFMigrationsHistory into per-schema tables. On a pre-#1101 database the
        // per-schema tables are empty, so EF re-runs InitialSchema and collides with
        // existing tables (42P07 on startup). MigrationHistoryBackfill.RunAsync (called from
        // Program.cs before MigrateAsync) fixes this by copying each module's rows from
        // public into its per-schema table before MigrateAsync runs.
        //
        // EnsureDatabaseAsync first (#4236) — see SharedDatabase_CrmAttendanceNotifications_
        // AllTablesMigrated above for why.
        var dbName = $"upgrade1101_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(dbName);
        var cs = postgres.GetConnectionString(dbName);

        var crmOpts = new DbContextOptionsBuilder<CrmDbContext>()
            .UseNpgsql(cs, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "crm"))
            .Options;
        var attOpts = new DbContextOptionsBuilder<AttendanceDbContext>()
            .UseNpgsql(cs, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "attendance"))
            .Options;
        var notifOpts = new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseNpgsql(cs, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "notifications"))
            .Options;

        // Collect each module's migration IDs (used to filter the shared public history).
        string[] crmIds;
        string[] attIds;
        string[] notifIds;
        await using (var crmCtx = new CrmDbContext(crmOpts))
        await using (var attCtx = new AttendanceDbContext(attOpts))
        await using (var notifCtx = new NotificationsDbContext(notifOpts))
        {
            crmIds = crmCtx.Database.GetMigrations().ToArray();
            attIds = attCtx.Database.GetMigrations().ToArray();
            notifIds = notifCtx.Database.GetMigrations().ToArray();

            // Step 1: Migrate with per-schema history to create all tables without the
            // #1052 collision. This gives us a correctly-migrated pre-#1101-equivalent DB.
            await crmCtx.Database.MigrateAsync();
            await attCtx.Database.MigrateAsync();
            await notifCtx.Database.MigrateAsync();
        }

        // Step 2: Move history from per-schema tables into public.__EFMigrationsHistory,
        // then clear per-schema tables — this is the pre-#1101 state we are simulating.
        await using (var conn = new NpgsqlConnection(cs))
        {
            await conn.OpenAsync();

            await using var moveCmd = conn.CreateCommand();
            moveCmd.CommandText = """
                CREATE TABLE IF NOT EXISTS public."__EFMigrationsHistory" (
                    "MigrationId" character varying(150) NOT NULL,
                    "ProductVersion" character varying(32) NOT NULL,
                    PRIMARY KEY ("MigrationId")
                );
                INSERT INTO public."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
                    SELECT "MigrationId", "ProductVersion" FROM crm."__EFMigrationsHistory"
                    UNION
                    SELECT "MigrationId", "ProductVersion" FROM attendance."__EFMigrationsHistory"
                    UNION
                    SELECT "MigrationId", "ProductVersion" FROM notifications."__EFMigrationsHistory"
                ON CONFLICT DO NOTHING;
                DELETE FROM crm."__EFMigrationsHistory";
                DELETE FROM attendance."__EFMigrationsHistory";
                DELETE FROM notifications."__EFMigrationsHistory";
                """;
            await moveCmd.ExecuteNonQueryAsync();
        }

        // Step 3: Apply the backfill — mirrors MigrationHistoryBackfill.RunAsync logic.
        // Per-schema tables are empty; public has all rows; guard tables exist → backfill fires.
        await using (var conn = new NpgsqlConnection(cs))
        {
            await conn.OpenAsync();
            await BackfillFromPublicAsync(conn, "crm", crmIds, "clients");
            await BackfillFromPublicAsync(conn, "attendance", attIds, "attendance_records");
            await BackfillFromPublicAsync(conn, "notifications", notifIds, "notification_requests");
        }

        // Step 4: MigrateAsync must be a no-op — no 42P07 collision with existing tables.
        await using var crmCtx2 = new CrmDbContext(crmOpts);
        await using var attCtx2 = new AttendanceDbContext(attOpts);
        await using var notifCtx2 = new NotificationsDbContext(notifOpts);

        await crmCtx2.Database.MigrateAsync();
        await attCtx2.Database.MigrateAsync();
        await notifCtx2.Database.MigrateAsync();

        // Step 5: Tables must be accessible (no 42P01 from missing objects).
        _ = await crmCtx2.Clients.CountAsync();
        _ = await attCtx2.AttendanceRecords.CountAsync();
        _ = await notifCtx2.Notifications.CountAsync();
    }

    // Mirrors MigrationHistoryBackfill.BackfillAsync in FlowOS.Web — keep in sync.
    private static async Task BackfillFromPublicAsync(
        NpgsqlConnection conn, string schema, string[] migrationIds, string guardTable)
    {
        await using var checkRows = conn.CreateCommand();
        checkRows.CommandText = $"SELECT EXISTS (SELECT 1 FROM {schema}.\"__EFMigrationsHistory\" LIMIT 1)";
        if ((bool)(await checkRows.ExecuteScalarAsync())!)
            return;

        await using var checkGuard = conn.CreateCommand();
        checkGuard.CommandText = """
            SELECT EXISTS (
                SELECT 1 FROM information_schema.tables
                WHERE table_schema = $1 AND table_name = $2
            )
            """;
        checkGuard.Parameters.AddWithValue(schema);
        checkGuard.Parameters.AddWithValue(guardTable);
        if (!(bool)(await checkGuard.ExecuteScalarAsync())!)
            return;

        await using var copy = conn.CreateCommand();
        copy.CommandText = $"""
            INSERT INTO {schema}."__EFMigrationsHistory" ("MigrationId", "ProductVersion")
            SELECT "MigrationId", "ProductVersion"
            FROM public."__EFMigrationsHistory"
            WHERE "MigrationId" = ANY($1)
            ON CONFLICT DO NOTHING
            """;
        copy.Parameters.AddWithValue(migrationIds);
        await copy.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task Memberships_MigratesCleanly()
    {
        await using var ctx = new MembershipsDbContext(await MigratedOptionsAsync<MembershipsDbContext>("memberships"));
        await ctx.Database.MigrateAsync();
    }

    [Fact]
    public async Task Payments_MigratesCleanly()
    {
        await using var ctx = new PaymentsDbContext(await MigratedOptionsAsync<PaymentsDbContext>("payments"));
        await ctx.Database.MigrateAsync();
    }

    [Fact]
    public async Task Shop_MigratesCleanly()
    {
        await using var ctx = new ShopDbContext(await MigratedOptionsAsync<ShopDbContext>("shop"));
        await ctx.Database.MigrateAsync();
    }

    [Fact]
    public async Task Gamification_MigratesCleanly()
    {
        await using var ctx = new GamificationDbContext(await MigratedOptionsAsync<GamificationDbContext>("gamification"));
        await ctx.Database.MigrateAsync();
    }

    [Fact]
    public async Task Practitioner_MigratesCleanly()
    {
        await using var ctx = new PractitionerDbContext(await MigratedOptionsAsync<PractitionerDbContext>("practitioner"));
        await ctx.Database.MigrateAsync();
    }

    [Fact]
    public async Task Telegram_MigratesCleanly()
    {
        await using var ctx = new TelegramDbContext(await MigratedOptionsAsync<TelegramDbContext>("telegram"));
        await ctx.Database.MigrateAsync();
    }

    [Fact]
    public async Task LearningPaths_MigratesCleanly()
    {
        await using var ctx = new LearningPathsDbContext(await MigratedOptionsAsync<LearningPathsDbContext>("learning_paths"));
        await ctx.Database.MigrateAsync();
    }

    [Fact]
    public async Task NoDuplicateMigrationIds()
    {
        var allIds = new List<(string Module, string Id)>();

        void Collect<T>(string module) where T : DbContext
        {
            var options = Options<T>(module + "_ids");
            using var ctx = (DbContext)Activator.CreateInstance(typeof(T), options)!;
            var ids = ctx.Database.GetMigrations();
            allIds.AddRange(ids.Select(id => (module, id)));
        }

        Collect<PlatformDbContext>("platform");
        Collect<IntegrationsDbContext>("integrations");
        Collect<SchedulingDbContext>("scheduling");
        Collect<BookingDbContext>("booking");
        Collect<CrmDbContext>("crm");
        Collect<AttendanceDbContext>("attendance");
        Collect<NotificationsDbContext>("notifications");
        Collect<MembershipsDbContext>("memberships");
        Collect<PaymentsDbContext>("payments");
        Collect<ShopDbContext>("shop");
        Collect<GamificationDbContext>("gamification");
        Collect<PractitionerDbContext>("practitioner");
        Collect<TelegramDbContext>("telegram");
        Collect<LearningPathsDbContext>("learning_paths");

        // Each module owns its own schema and __EFMigrationsHistory table, so
        // cross-module ID collisions are harmless. Only intra-module duplicates
        // (two migrations with the same ID inside one module) would cause a runtime error.
        var duplicates = allIds
            .GroupBy(x => x.Module)
            .SelectMany(moduleGroup => moduleGroup
                .GroupBy(x => x.Id)
                .Where(g => g.Count() > 1)
                .Select(g => $"{g.Key} (module: {moduleGroup.Key})"))
            .ToList();

        Assert.True(duplicates.Count == 0,
            $"Duplicate migration IDs found within a module:{Environment.NewLine}{string.Join(Environment.NewLine, duplicates)}");
    }
}

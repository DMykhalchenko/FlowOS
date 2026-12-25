using FlowOS.BuildingBlocks.Infrastructure.Analytics;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using FlowOS.Modules.Conversations.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Modules.Messenger.Infrastructure.Persistence;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// PostgreSQL, not SQLite and certainly not InMemory (ADR-0015, #2550).
//
// InMemory was never an option: it ignores transactions entirely, so the rollback test — the one
// that carries the whole atomicity claim — would have passed against it while proving nothing.
//
// SQLite was the first attempt, and it was rejected twice over. It drags in a SQLitePCLRaw build
// with a known high-severity advisory (NU1903) whose fix exists only as a prerelease, and silencing
// a vulnerability audit to keep a test green is not a trade this repo makes. It also is not the
// database: it forced the outbox's key into a shape PostgreSQL did not require, and it cannot create
// RelationshipsDbContext at all (a `'[]'::jsonb` column default), which meant the platform-scope test
// had to be run against a hand-mapped stand-in rather than the real context.
//
// Postgres removes all three problems at once — same engine, same migrations, same DDL as production.
// The cost is honest and stated: these tests carry [Trait("Category", "RequiresContainer")] and so are
// excluded from the fast/ci gates, and run via ./dev.ps1 integration.
public sealed class OutboxFixture : IAsyncLifetime
{
    // #4236 — was its own dedicated PostgreSqlContainer ("flowos_outbox_test"), one of nine sites that
    // each spun up a container. SharedPostgresContainer's .WithReuse(true) collapses this to the SAME
    // physical container every other integration-test project asks for; a fresh GUID-suffixed database
    // on it keeps this fixture exactly as isolated as its own dedicated container was.
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_outbox_test_" + Guid.NewGuid().ToString("N");

    public string ConnectionString => _postgres.GetConnectionString(_databaseName);

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseFromTemplateAsync(_databaseName, "outbox", MigrateAllAsync);
    }

    // Runs once per test process (flowos-ops#2537): the result is the template every fixture's database is cloned from.
    private static async Task MigrateAllAsync(string connectionString)
    {
        // The outbox table is created by its owner, exactly as in production (PlatformDbContext holds
        // the migration; every other context maps the same table with ExcludeFromMigrations so that 16
        // contexts do not each try to create it). Standing up the owner rather than hand-writing the
        // DDL keeps the test honest about the table production actually builds.
        //
        // Called AFTER the migrations below (see the end of this method) — one order for every world
        // since #2995. Shared with every other fixture (#2579): a payments fixture that lacked this
        // table failed four tests with a 42P01 and turned main red, blamed on webhook idempotency it had
        // never touched.

        await using (var crm = new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>()
            .UseNpgsql(connectionString).Options))
        {
            await crm.Database.MigrateAsync();
        }

        await using (var relationships = new RelationshipsDbContext(
            new DbContextOptionsBuilder<RelationshipsDbContext>().UseNpgsql(connectionString).Options))
        {
            await relationships.Database.MigrateAsync();
        }

        // Booking and Scheduling: the waitlist-promotion test (#2555) needs a real slot, real bookings
        // and a real queue, because the claim under test is that THE QUEUE MOVES IN THE DATABASE.
        await using (var booking = new BookingDbContext(
            new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(connectionString).Options))
        {
            await booking.Database.MigrateAsync();
        }

        await using (var scheduling = new SchedulingDbContext(
            new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(connectionString).Options))
        {
            await scheduling.Database.MigrateAsync();
        }

        // Memberships: #8286's origin backfill reads membership_purchases beside bookings, so the table must exist in the same test database.
        await using (var memberships = new FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext(
            new DbContextOptionsBuilder<FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext>().UseNpgsql(connectionString).Options))
        {
            await memberships.Database.MigrateAsync();
        }

        // Payments: #3250's trial-policy-change audit travels through the event log, so the audit table
        // (and the trial-policy table that raises the event) must exist in the same test database.
        await using (var payments = new PaymentsDbContext(
            new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(connectionString).Options))
        {
            await payments.Database.MigrateAsync();
        }

        // Attendance: #4639's AttendanceMarked.ClientId projection test needs the real attendance_records
        // table, migrated the same way every other module's is here.
        //
        // Unlike its siblings above, this one CANNOT use the bare default history-table location: the
        // Attendance and CRM modules' very first migrations were both scaffolded in the same minute and
        // are both literally named "20260602192611_InitialSchema" — distinct content, identical id. In
        // production that collision is harmless because every module's history table lives in ITS OWN
        // schema (AttendanceInfrastructureExtensions: "attendance"). Left on the shared default (public
        // schema) here, CRM's migration above already wrote a row under that exact id, so Attendance's
        // OWN pending-migrations check reads it as "already applied", skips InitialSchema — which is the
        // migration that creates the "attendance" schema in the first place — and the next one fails with
        // "schema \"attendance\" does not exist". Scoping the history table the same way production does
        // is the fix, not a workaround: it is what makes THIS module's id collision-proof against every
        // other module sharing this fixture's connection.
        await using (var attendance = new AttendanceDbContext(
            new DbContextOptionsBuilder<AttendanceDbContext>()
                .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "attendance"))
                .Options))
        {
            await attendance.Database.MigrateAsync();
        }

        // Leasing: #4647's rent charge travels through the event log from a REAL ScheduleCreated, so the
        // rent_charges table (and the unique index that holds one-charge-per-occurrence) must be here too.
        await using (var leasing = new LeasingDbContext(
            new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(connectionString).Options))
        {
            await leasing.Database.MigrateAsync();
        }

        // #7449 — Conversations: the first-send race, the participant-scoped reads and the Message probe are tested
        // against the real tables and the real unique index on the pair. Shares public.__EFMigrationsHistory like
        // Leasing above; its schema is its own.
        await using (var conversations = new ConversationsDbContext(
            new DbContextOptionsBuilder<ConversationsDbContext>().UseNpgsql(connectionString).Options))
        {
            await conversations.Database.MigrateAsync();
        }

        // #6064 — the Messenger and ContentHub probe integration tests need their own tables here too.
        // Messenger shares the public.__EFMigrationsHistory table like Booking/Scheduling/Payments/Leasing
        // above (its own first migration id does not collide with any of theirs); ContentHubPlatformDbContext
        // already owns a dedicated schema+table (content_hub.__ef_migrations_history_platform), so it needs
        // no such check.
        await using (var messenger = new MessengerDbContext(
            new DbContextOptionsBuilder<MessengerDbContext>().UseNpgsql(connectionString).Options))
        {
            await messenger.Database.MigrateAsync();
        }

        await using (var contentHub = new ContentHubPlatformDbContext(
            new DbContextOptionsBuilder<ContentHubPlatformDbContext>().UseNpgsql(connectionString).Options))
        {
            await contentHub.Database.MigrateAsync();
        }

        // #6078 — the Practitioner probe integration tests need their own tables here too. Shares the
        // public.__EFMigrationsHistory table like Booking/Scheduling/Payments/Leasing/Messenger above;
        // its own first migration id does not collide with any of theirs.
        await using (var practitioner = new PractitionerDbContext(
            new DbContextOptionsBuilder<PractitionerDbContext>().UseNpgsql(connectionString).Options))
        {
            await practitioner.Database.MigrateAsync();
        }

        // Zoom Z1 (#10373) — the two Zoom emptiness probes read the real integrations.zoom_* tables; running the module's
        // own migration here is also the one place a Postgres applies it before CI does the whole app.
        await using (var integrations = new FlowOS.Modules.Integrations.Infrastructure.Persistence.IntegrationsDbContext(
            new DbContextOptionsBuilder<FlowOS.Modules.Integrations.Infrastructure.Persistence.IntegrationsDbContext>().UseNpgsql(connectionString).Options))
        {
            await integrations.Database.MigrateAsync();
        }

        // #6095 — the account-merge notification-preference handler tests need the real
        // notification_preferences / platform_notification_preferences / platform_quiet_hours /
        // platform_digest_preferences tables here too. Its own "notifications" schema-scoped
        // migrations history table (NotificationsInfrastructureExtensions) means its first migration's
        // id cannot collide with any sibling sharing the public.__EFMigrationsHistory table above.
        await using (var notifications = new NotificationsDbContext(
            new DbContextOptionsBuilder<NotificationsDbContext>()
                .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "notifications"))
                .Options))
        {
            await notifications.Database.MigrateAsync();
        }

        // Now, after every migration: no-op if a migration already owns the table, build it otherwise.
        await OutboxSchema.EnsureCreatedAsync(connectionString);

        // #4149 — the analytics projection worker owns its own migration (its tables exist nowhere
        // else), so it just needs to run after the outbox table it reads is in place.
        await using var analytics = new AnalyticsDbContext(
            new DbContextOptionsBuilder<AnalyticsDbContext>().UseNpgsql(connectionString).Options);
        await analytics.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => _postgres.DisposeAsync();

}

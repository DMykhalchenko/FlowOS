using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.Compliance.Infrastructure.Persistence;
using FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.TestKit;

// #2987 — the world a role-driven scenario (#2986) runs in: one real Postgres, the module schemas the
// money path touches, and a clock the scenario owns.
//
// It exists because every scenario needs the SAME world — a tenant, a host who owns it, a student, a
// class at a known time and price — and hand-rolling that per file is how a scenario suite rots: the
// setup drifts, and a scenario ends up asserting against a world no real studio could be in.
//
// Two things it deliberately encapsulates, because both have already cost a debugging session:
//
//   1. The outbox table. Every module write raises domain events into `flowos.outbox_messages` in the
//      SAME SaveChanges, so a world without that table cannot persist anything at all. Who CREATES it
//      used to depend on the world's module set — `PlatformDbContext` owns the DDL
//      (`AddOutbox(ownsMigration: true)`), so a world with Platform had to skip the helper and a world
//      without it had to call one, and getting it wrong failed in opposite directions. #2995 removed
//      that choice: the helper is now called after migrations and decides for itself — table present,
//      no-op; absent, built from the owner's own model. One call, every world.
//
//   2. FlowOS is one database with a schema per module, not a database per module. So a single
//      connection string serves every context, and a scenario that needs another module adds its
//      context to `Migrate` rather than standing up a second container — naming that module's
//      migrations-history schema as it does, which `MigrateAsync` explains at length (#3692).
// USE IT AS A CLASS FIXTURE (`IClassFixture<ScenarioWorld>`), not per test method. Standing up a
// Postgres container costs seconds and real memory, and xUnit runs test CLASSES in parallel — so a world
// per `[Fact]` multiplies quietly: three scenario files at six facts each is fifteen concurrent
// databases, which starves the machine and shows up as unrelated time-based tests failing elsewhere in
// the same run. Sharing is safe because a scenario's isolation comes from its own TENANT, which is how
// the real system separates studios anyway — one database, many tenants (ADR-0002).
public sealed class ScenarioWorld : IAsyncLifetime, IAsyncDisposable
{
    private SharedPostgresContainer? _postgres;

    // xUnit constructs a class fixture with no arguments and then awaits InitializeAsync.
    public ScenarioWorld() { }

    private ScenarioWorld(SharedPostgresContainer postgres, string connectionString, ScenarioClock clock)
    {
        _postgres = postgres;
        ConnectionString = connectionString;
        Clock = clock;
    }

    public async Task InitializeAsync()
    {
        var started = await StartAsync().ConfigureAwait(false);
        _postgres = started._postgres;
        ConnectionString = started.ConnectionString;
        Clock = started.Clock;
    }

    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    public string ConnectionString { get; private set; } = string.Empty;

    // Injected, never DateTimeOffset.UtcNow inside a builder: a scenario that says "a class tomorrow at
    // 10:00" must mean the same thing at 23:59 as at noon. A suite that is flaky one hour a day teaches
    // people to re-run it, which is how a real failure gets re-run away.
    public ScenarioClock Clock { get; private set; } = new(DefaultNow);

    public static async Task<ScenarioWorld> StartAsync(DateTimeOffset? now = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // #4236 — was its own dedicated PostgreSqlContainer ("flowos_scenario"), one of nine sites that
        // each spun up a container. SharedPostgresContainer's .WithReuse(true) collapses this to the SAME
        // physical container every other integration-test project asks for; a fresh GUID-suffixed
        // database on it keeps this world exactly as isolated as its own dedicated container was.
        var postgres = new SharedPostgresContainer();
        await postgres.InitializeAsync().ConfigureAwait(false);

        var databaseName = "flowos_scenario_" + Guid.NewGuid().ToString("N");
        // flowos-ops#2537 — the module set below is migrated once per test process into a template and each
        // world is a clone of it (SharedPostgresContainer.EnsureDatabaseFromTemplateAsync). Any change to the
        // set, the schemas or the order changes the SAME template for every world, so there is one list.
        await postgres.EnsureDatabaseFromTemplateAsync(databaseName, "scenario", MigrateScenarioModulesAsync).ConfigureAwait(false);
        var connectionString = postgres.GetConnectionString(databaseName);

        return new ScenarioWorld(postgres, connectionString, new ScenarioClock(now ?? DefaultNow));
    }

    private static async Task MigrateScenarioModulesAsync(string connectionString)
    {
        await MigrateAsync<PlatformDbContext>(connectionString, o => new PlatformDbContext(o), "public").ConfigureAwait(false);
        await MigrateAsync<PractitionerDbContext>(connectionString, o => new PractitionerDbContext(o), "public").ConfigureAwait(false);
        await MigrateAsync<SchedulingDbContext>(connectionString, o => new SchedulingDbContext(o), "public").ConfigureAwait(false);
        await MigrateAsync<BookingDbContext>(connectionString, o => new BookingDbContext(o), "public").ConfigureAwait(false);
        await MigrateAsync<CrmDbContext>(connectionString, o => new CrmDbContext(o), "crm").ConfigureAwait(false);
        await MigrateAsync<PaymentsDbContext>(connectionString, o => new PaymentsDbContext(o), "public").ConfigureAwait(false);
        // #3128/#6142 — the contact-disclosure audit control's own schema.
        await MigrateAsync<ComplianceDbContext>(connectionString, o => new ComplianceDbContext(o), "public").ConfigureAwait(false);
        await MigrateAsync<DeveloperPlatformDbContext>(connectionString, o => new DeveloperPlatformDbContext(o), "public").ConfigureAwait(false);
        // #3961 — "public" mirrors this context's own DI registration (MembershipsInfrastructureExtensions
        // pins MigrationsHistoryTable to public); the history schema is not a free choice, see below.
        await MigrateAsync<MembershipsDbContext>(connectionString, o => new MembershipsDbContext(o), "public").ConfigureAwait(false);
        await MigrateAsync<NotificationsDbContext>(connectionString, o => new NotificationsDbContext(o), "notifications").ConfigureAwait(false);
        // #7528 — the /invite/{token} page asks the teacher-invitation space first, so a public sweep reaches its tables;
        // "public" mirrors RelationshipsInfrastructureExtensions' own MigrationsHistoryTable.
        await MigrateAsync<RelationshipsDbContext>(connectionString, o => new RelationshipsDbContext(o), "public").ConfigureAwait(false);
        // #9277 — the newcomer decision (TrialEligibilityLookup) reads what a person attended, so every public booking path reaches
        // these tables; "attendance" mirrors AttendanceInfrastructureExtensions' own MigrationsHistoryTable.
        await MigrateAsync<AttendanceDbContext>(connectionString, o => new AttendanceDbContext(o), "attendance").ConfigureAwait(false);
        await MigrateAsync<ContentHubDbContext>(connectionString, o => new ContentHubDbContext(o), "public").ConfigureAwait(false);
        // ContentHubInfrastructureExtensions pins ContentHubPlatformDbContext to its own history TABLE, not
        // just its own schema — the two-arg schema-only overload below cannot express that, hence the
        // dedicated table-name overload.
        await MigrateAsync<ContentHubPlatformDbContext>(
            connectionString, o => new ContentHubPlatformDbContext(o), "content_hub", "__ef_migrations_history_platform")
            .ConfigureAwait(false);

        // After migrations, unconditionally (#2995). Platform's migration has already created the table
        // in this world, so this is a no-op here — but calling it keeps one rule for every world.
        await OutboxSchema.EnsureCreatedAsync(connectionString).ConfigureAwait(false);
    }

    // A fixed instant rather than reading DateTimeOffset.UtcNow at every call site: every scenario then
    // describes the same world for the length of one run, and a failure reproduces instead of depending
    // on the hour/day it happened to run.
    //
    // #3351 — that instant must itself be captured freshly, not hardcoded to a calendar date. A hardcoded
    // `new(2026, 3, 2, ...)` was itself "now" once, then quietly aged into the real past as the calendar
    // moved on — and a scenario building a slot via the real, guarded CreateScheduleSlotHandler with
    // Clock.Tomorrow(...) started failing `schedule.slot_start_in_past` for a reason with nothing to do
    // with its own logic. `static readonly` still evaluates this exactly once for the whole test run, so
    // the reproducibility this field exists for is unaffected — only the staleness is fixed.
    private static readonly DateTimeOffset DefaultNow = DateTimeOffset.UtcNow;

    public DbContextOptions<TContext> OptionsFor<TContext>() where TContext : DbContext
        => new DbContextOptionsBuilder<TContext>().UseNpgsql(ConnectionString).Options;

    // `historySchema` has NO default, and that is the fix for #3692 rather than an inconvenience.
    //
    // Three modules ship a migration with the SAME id — `20260602192611_InitialSchema` (CRM,
    // Notifications, Attendance). Production keeps them apart by pinning each context's history table to
    // its own schema (#1101, and `MigrationHistoryPinnedGuardTests` enforces that every DI registration
    // does so). This world built its options by hand and pinned nothing, so every context shared
    // `public.__EFMigrationsHistory` — which worked only for as long as no two of those three were in it.
    //
    // Adding Notifications seventh made the collision real, and the way it failed is the reason this
    // parameter is required. EF found the shared id already recorded — by CRM, migrated two lines above —
    // and SKIPPED Notifications' InitialSchema without a word. The tables were never created; the next
    // Notifications migration then tried to alter one, and the world threw. Because the world is a
    // COLLECTION fixture, that throw is a fixture-initialisation failure, so it fails every test in the
    // assembly — scenarios that never heard of Notifications reported
    // `42P01: relation "notifications.notification_requests" does not exist`, which names a module they
    // do not use and points nowhere near the fixture that actually broke.
    //
    // A default of "public" would have made the next context added silently re-enter exactly that state.
    // So the caller states the schema, and the answer must match what the module's own
    // `Add<Module>Infrastructure` pins.
    private static Task MigrateAsync<TContext>(
        string connectionString,
        Func<DbContextOptions<TContext>, TContext> factory,
        string historySchema)
        where TContext : DbContext
        => MigrateAsync(connectionString, factory, historySchema, "__EFMigrationsHistory");

    private static async Task MigrateAsync<TContext>(
        string connectionString,
        Func<DbContextOptions<TContext>, TContext> factory,
        string historySchema,
        string historyTable)
        where TContext : DbContext
    {
        var options = new DbContextOptionsBuilder<TContext>()
            .UseNpgsql(connectionString, npgsql => npgsql
                .MigrationsHistoryTable(historyTable, historySchema)
                .EnableRetryOnFailure(maxRetryCount: 4, maxRetryDelay: TimeSpan.FromSeconds(4), errorCodesToAdd: null))
            .Options;
        await using var context = factory(options);
        await context.Database.MigrateAsync().ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (_postgres is not null)
            await _postgres.DisposeAsync().ConfigureAwait(false);
    }
}

// The scenario's clock. Scenarios read times off this and move it deliberately, so "the class has now
// started" is an act in the story rather than a wait.
public sealed class ScenarioClock
{
    public ScenarioClock(DateTimeOffset now) => Now = now;

    public DateTimeOffset Now { get; private set; }

    public DateTimeOffset Tomorrow(int hour, int minute = 0)
        => new DateTimeOffset(Now.Year, Now.Month, Now.Day, hour, minute, 0, TimeSpan.Zero).AddDays(1);

    public void Advance(TimeSpan by) => Now = Now.Add(by);
}

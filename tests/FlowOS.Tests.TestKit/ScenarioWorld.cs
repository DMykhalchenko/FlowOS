using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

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
//   1. **Who creates the outbox table depends on which modules the world contains**, and getting it
//      wrong fails in opposite directions. `PlatformDbContext` declares `AddOutbox(ownsMigration: true)`
//      — it owns the DDL; every other context maps the same table but excludes it from migrations, or
//      sixteen migrations would each try to create it. So:
//        · a world WITH Platform (this one) must NOT call `OutboxSchema.EnsureCreated` — Platform's
//          migration creates it, and pre-creating it makes that migration fail with 42P07;
//        · a world WITHOUT Platform (e.g. the payments-only PaymentWebhookEndpointTests) MUST call it
//          before migrating, because otherwise no table exists and no write can persist at all — and
//          `EnsureCreated` no-ops once any schema is present, so calling it late silently does nothing
//          (#2579).
//      Encapsulating it here means the choice is made once, by the world that knows its own modules,
//      instead of by each scenario guessing. This was found by the kit's own test failing, not by
//      reading the code — the rule is invisible until two modules meet.
//
//   2. FlowOS is one database with a schema per module, not a database per module. So a single
//      connection string serves every context, and a scenario that needs another module adds its
//      context to `Migrate` rather than standing up a second container.
public sealed class ScenarioWorld : IAsyncDisposable
{
    private readonly PostgreSqlContainer _postgres;

    private ScenarioWorld(PostgreSqlContainer postgres, string connectionString, ScenarioClock clock)
    {
        _postgres = postgres;
        ConnectionString = connectionString;
        Clock = clock;
    }

    public string ConnectionString { get; }

    // Injected, never DateTimeOffset.UtcNow inside a builder: a scenario that says "a class tomorrow at
    // 10:00" must mean the same thing at 23:59 as at noon. A suite that is flaky one hour a day teaches
    // people to re-run it, which is how a real failure gets re-run away.
    public ScenarioClock Clock { get; }

    public static async Task<ScenarioWorld> StartAsync(DateTimeOffset? now = null, CancellationToken cancellationToken = default)
    {
        var postgres = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("flowos_scenario")
            .WithUsername("test")
            .WithPassword("test")
            .Build();

        await postgres.StartAsync(cancellationToken).ConfigureAwait(false);
        var connectionString = postgres.GetConnectionString();

        // Platform FIRST, and no OutboxSchema.EnsureCreated — see the note above. Platform's migration
        // owns flowos.outbox_messages, so it must be the thing that creates it; every later context maps
        // that table while excluding it from its own migrations.
        await MigrateAsync<PlatformDbContext>(connectionString, o => new PlatformDbContext(o)).ConfigureAwait(false);
        await MigrateAsync<PractitionerDbContext>(connectionString, o => new PractitionerDbContext(o)).ConfigureAwait(false);
        await MigrateAsync<SchedulingDbContext>(connectionString, o => new SchedulingDbContext(o)).ConfigureAwait(false);
        await MigrateAsync<BookingDbContext>(connectionString, o => new BookingDbContext(o)).ConfigureAwait(false);
        await MigrateAsync<CrmDbContext>(connectionString, o => new CrmDbContext(o)).ConfigureAwait(false);
        await MigrateAsync<PaymentsDbContext>(connectionString, o => new PaymentsDbContext(o)).ConfigureAwait(false);

        return new ScenarioWorld(postgres, connectionString, new ScenarioClock(now ?? DefaultNow));
    }

    // A fixed instant rather than "now": every scenario then describes the same world on every run, and
    // a failure reproduces instead of depending on the day it happened to run.
    private static readonly DateTimeOffset DefaultNow = new(2026, 3, 2, 9, 0, 0, TimeSpan.Zero);

    public DbContextOptions<TContext> OptionsFor<TContext>() where TContext : DbContext
        => new DbContextOptionsBuilder<TContext>().UseNpgsql(ConnectionString).Options;

    private static async Task MigrateAsync<TContext>(string connectionString, Func<DbContextOptions<TContext>, TContext> factory)
        where TContext : DbContext
    {
        var options = new DbContextOptionsBuilder<TContext>().UseNpgsql(connectionString).Options;
        await using var context = factory(options);
        await context.Database.MigrateAsync().ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync().ConfigureAwait(false);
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

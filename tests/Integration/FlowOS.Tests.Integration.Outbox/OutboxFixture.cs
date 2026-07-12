using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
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
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("flowos_outbox_test")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    public string ConnectionString => _postgres.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        // The outbox table is created by its owner, exactly as in production (PlatformDbContext holds
        // the migration; every other context maps the same table with ExcludeFromMigrations so that 16
        // contexts do not each try to create it). Standing up the owner rather than hand-writing the
        // DDL keeps the test honest about the table production actually builds.
        await using (var owner = new OutboxOwnerContext(new DbContextOptionsBuilder<OutboxOwnerContext>()
            .UseNpgsql(ConnectionString).Options))
        {
            await owner.Database.EnsureCreatedAsync();
        }

        await using (var crm = new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>()
            .UseNpgsql(ConnectionString).Options))
        {
            await crm.Database.MigrateAsync();
        }

        await using (var relationships = new RelationshipsDbContext(
            new DbContextOptionsBuilder<RelationshipsDbContext>().UseNpgsql(ConnectionString).Options))
        {
            await relationships.Database.MigrateAsync();
        }

        // Booking and Scheduling: the waitlist-promotion test (#2555) needs a real slot, real bookings
        // and a real queue, because the claim under test is that THE QUEUE MOVES IN THE DATABASE.
        await using (var booking = new BookingDbContext(
            new DbContextOptionsBuilder<BookingDbContext>().UseNpgsql(ConnectionString).Options))
        {
            await booking.Database.MigrateAsync();
        }

        await using var scheduling = new SchedulingDbContext(
            new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(ConnectionString).Options);
        await scheduling.Database.MigrateAsync();
    }

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    private sealed class OutboxOwnerContext : DbContext
    {
        public OutboxOwnerContext(DbContextOptions<OutboxOwnerContext> options) : base(options) { }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.AddOutbox(ownsMigration: true);
        }
    }
}

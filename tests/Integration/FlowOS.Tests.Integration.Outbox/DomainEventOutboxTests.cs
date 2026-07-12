using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// ADR-0015 / #2549. The claim under test is ATOMICITY: a domain event exists if and only if the
// aggregate's transaction committed. Everything else the outbox does is downstream of that.
//
// SQLite, not the InMemory provider: InMemory ignores transactions entirely, so the rollback test —
// the one that matters — would pass against it while proving nothing.
public sealed class DomainEventOutboxTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    public DomainEventOutboxTests()
    {
        _connection = new SqliteConnection("Filename=:memory:");
        _connection.Open();

        // The outbox table is created by its OWNER, exactly as in production: PlatformDbContext holds
        // the migration and every other context maps the same table with ExcludeFromMigrations, so
        // that 16 contexts do not each try to create it. A module context's EnsureCreated() therefore
        // does NOT create it — which is why this fixture stands up the owner first, rather than
        // quietly hand-writing the DDL and testing a table that production never builds this way.
        using var owner = new OutboxOwnerContext(new DbContextOptionsBuilder<OutboxOwnerContext>()
            .UseSqlite(_connection).Options);
        CreateTablesFor(owner);
    }

    // CreateTables(), not EnsureCreated(). EnsureCreated is "create the database IF IT DOES NOT
    // EXIST" — so the first context to call it wins and every later one silently creates nothing,
    // which is how the fixture ended up with an outbox table and no `clients` table. CreateTables
    // emits the DDL for THIS context's model, every time, which is what a fixture spanning several
    // contexts on one connection actually needs.
    private static void CreateTablesFor(DbContext ctx) =>
        ctx.Database.GetService<IRelationalDatabaseCreator>().CreateTables();

    private sealed class OutboxOwnerContext : DbContext
    {
        public OutboxOwnerContext(DbContextOptions<OutboxOwnerContext> options) : base(options) { }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.AddOutbox(ownsMigration: true);
        }
    }

    public void Dispose() => _connection.Dispose();

    private CrmDbContext NewCrmContext(bool create = true)
    {
        var ctx = new CrmDbContext(new DbContextOptionsBuilder<CrmDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(_interceptor)
            .Options);

        if (create)
        {
            CreateTablesFor(ctx);
        }

        return ctx;
    }

    // A purpose-built context for the ONE platform-owned aggregate this suite needs, rather than the
    // real RelationshipsDbContext — which maps a `'[]'::jsonb` column default and therefore cannot be
    // created on SQLite at all. That is a fact about PostgreSQL syntax, not about the outbox, and the
    // claim under test here belongs to the INTERCEPTOR: where it reads an event's scope from. Mapping
    // the aggregate minimally isolates that claim instead of dragging a provider quirk into it.
    private PlatformScopeContext NewPlatformScopeContext()
    {
        var ctx = new PlatformScopeContext(new DbContextOptionsBuilder<PlatformScopeContext>()
            .UseSqlite(_connection)
            .AddInterceptors(_interceptor)
            .Options);
        CreateTablesFor(ctx);
        return ctx;
    }

    private sealed class PlatformScopeContext : DbContext
    {
        public PlatformScopeContext(DbContextOptions<PlatformScopeContext> options) : base(options) { }

        public DbSet<StudentProfile> StudentProfiles => Set<StudentProfile>();

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.AddOutbox();

            builder.Entity<StudentProfile>(b =>
            {
                b.ToTable("student_profiles_probe");
                b.HasKey(p => p.Id);
                b.Property(p => p.Id).HasConversion(id => id.Value, raw => new StudentProfileId(raw));
                b.Property(p => p.ActorId).HasConversion(id => id.Value, raw => new PlatformActorId(raw));
                b.Property(p => p.DisplayName);
                b.Property(p => p.Status);
                b.Property(p => p.CreatedAtUtc);
                b.Property(p => p.OnboardingSkipped);
                b.Ignore(p => p.DisciplinePreferences);
                b.Ignore(p => p.Location);
                b.Ignore(p => p.DomainEvents);
            });
        }
    }

    [Fact]
    public async Task CommittedAggregate_WritesItsEventsToTheOutbox()
    {
        await using var db = NewCrmContext();

        db.Clients.Add(Client.Create(new TenantId(Guid.NewGuid()), "Ніна", "Д", "nina@example.com", gdprConsentGiven: true));
        await db.SaveChangesAsync();

        var events = await db.Set<OutboxMessage>().ToListAsync();

        var message = Assert.Single(events);
        Assert.Contains("ClientCreated", message.EventType, StringComparison.Ordinal);
    }

    // THE test. An in-process dispatcher after SaveChanges cannot make this pass: it fires on work
    // that may still roll back. The event is written by the same INSERT batch, in the same
    // transaction, as the aggregate — so when the aggregate dies, the event dies with it.
    [Fact]
    public async Task RolledBackAggregate_LeavesNoEventBehind()
    {
        await using var db = NewCrmContext();
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            db.Clients.Add(Client.Create(new TenantId(Guid.NewGuid()), "Ніна", "Д", "nina@example.com", gdprConsentGiven: true));
            await db.SaveChangesAsync();

            await tx.RollbackAsync();
        }

        await using var fresh = NewCrmContext(create: false);
        Assert.Empty(await fresh.Set<OutboxMessage>().ToListAsync());
        Assert.Empty(await fresh.Clients.ToListAsync());
    }

    [Fact]
    public async Task TenantOwnedAggregate_StampsTheEventWithItsOwnTenant()
    {
        var tenant = new TenantId(Guid.NewGuid());
        await using var db = NewCrmContext();

        db.Clients.Add(Client.Create(tenant, "Марія", "К", "maria@example.com", gdprConsentGiven: true));
        await db.SaveChangesAsync();

        var message = Assert.Single(await db.Set<OutboxMessage>().ToListAsync());
        Assert.Equal(tenant, message.TenantId);
    }

    // The scope is read from the AGGREGATE, never from the event: 10 of the 38 event-raising
    // aggregates are IPlatformOwned and have no tenant at all. A null here means "platform scope",
    // and the alternative — inventing a tenant so the column can be non-null — would plant a lie
    // that every future projection would faithfully honour.
    [Fact]
    public async Task PlatformOwnedAggregate_CarriesNoTenant_RatherThanAFabricatedOne()
    {
        await using var db = NewPlatformScopeContext();

        db.StudentProfiles.Add(StudentProfile.Provision(new PlatformActorId(Guid.NewGuid()), "Ніна"));
        await db.SaveChangesAsync();

        var message = Assert.Single(await db.Set<OutboxMessage>().ToListAsync());
        Assert.Null(message.TenantId);
    }

    [Fact]
    public async Task DrainedEvents_AreClearedFromTheAggregate_SoASecondSaveDoesNotDuplicateThem()
    {
        await using var db = NewCrmContext();

        var client = Client.Create(new TenantId(Guid.NewGuid()), "Олег", "П", "oleg@example.com", gdprConsentGiven: true);
        db.Clients.Add(client);
        await db.SaveChangesAsync();

        client.Inactivate();
        await db.SaveChangesAsync();

        var events = await db.Set<OutboxMessage>().OrderBy(m => m.Sequence).ToListAsync();

        Assert.Equal(2, events.Count);
        Assert.Contains("ClientCreated", events[0].EventType, StringComparison.Ordinal);
        Assert.Contains("ClientInactivated", events[1].EventType, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EventTheDomainStamped_KeepsTheDomainsMoment_NotTheCommitMoment()
    {
        await using var db = NewCrmContext();

        var before = DateTimeOffset.UtcNow;
        var client = Client.Create(new TenantId(Guid.NewGuid()), "Ніна", "Д", "nina@example.com", gdprConsentGiven: true);
        var raised = (DateTimeOffset)client.DomainEvents.Single()
            .GetType().GetProperty("OccurredAtUtc")!.GetValue(client.DomainEvents.Single())!;

        db.Clients.Add(client);
        await db.SaveChangesAsync();

        var message = Assert.Single(await db.Set<OutboxMessage>().ToListAsync());
        Assert.Equal(raised, message.OccurredAtUtc, TimeSpan.FromMilliseconds(1));
        Assert.True(message.OccurredAtUtc >= before);
    }
}

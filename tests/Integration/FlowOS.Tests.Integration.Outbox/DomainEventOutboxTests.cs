using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// ADR-0015 / #2549. The claim under test is ATOMICITY: a domain event exists if and only if the
// aggregate's transaction committed. Everything else the outbox does is downstream of that.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class DomainEventOutboxTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    public DomainEventOutboxTests(OutboxFixture db) => _db = db;

    private CrmDbContext Crm() => new(new DbContextOptionsBuilder<CrmDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private RelationshipsDbContext Relationships() => new(new DbContextOptionsBuilder<RelationshipsDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private static Client NewClient(TenantId tenant) =>
        Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", gdprConsentGiven: true);

    private async Task<List<OutboxMessage>> EventsForAsync(TenantId tenant)
    {
        await using var log = Log();
        return await log.Messages.Where(m => m.TenantId == tenant).OrderBy(m => m.Sequence).ToListAsync();
    }

    [Fact]
    public async Task CommittedAggregate_WritesItsEventsToTheOutbox()
    {
        var tenant = new TenantId(Guid.NewGuid());

        await using (var db = Crm())
        {
            db.Clients.Add(NewClient(tenant));
            await db.SaveChangesAsync();
        }

        var message = Assert.Single(await EventsForAsync(tenant));
        Assert.Contains("ClientCreated", message.EventType, StringComparison.Ordinal);
    }

    // THE test. An in-process dispatcher after SaveChanges cannot make this pass: it fires on work that
    // may still roll back. The event is written by the same INSERT batch, in the same transaction, as
    // the aggregate — so when the aggregate dies, the event dies with it.
    [Fact]
    public async Task RolledBackAggregate_LeavesNoEventBehind()
    {
        var tenant = new TenantId(Guid.NewGuid());

        await using (var db = Crm())
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            db.Clients.Add(NewClient(tenant));
            await db.SaveChangesAsync();
            await tx.RollbackAsync();
        }

        Assert.Empty(await EventsForAsync(tenant));

        await using var fresh = Crm();
        Assert.Empty(await fresh.Clients.Where(c => c.TenantId == tenant).ToListAsync());
    }

    [Fact]
    public async Task TenantOwnedAggregate_StampsTheEventWithItsOwnTenant()
    {
        var tenant = new TenantId(Guid.NewGuid());

        await using (var db = Crm())
        {
            db.Clients.Add(NewClient(tenant));
            await db.SaveChangesAsync();
        }

        var message = Assert.Single(await EventsForAsync(tenant));
        Assert.Equal(tenant, message.TenantId);
    }

    // The scope is read from the AGGREGATE, never from the event: 10 of the 38 event-raising aggregates
    // are IPlatformOwned and have no tenant at all. A null here means "platform scope", and the
    // alternative — inventing a tenant so the column can be non-null — would plant a lie that every
    // future projection would faithfully honour.
    [Fact]
    public async Task PlatformOwnedAggregate_CarriesNoTenant_RatherThanAFabricatedOne()
    {
        var actor = new PlatformActorId(Guid.NewGuid());

        await using (var db = Relationships())
        {
            db.StudentProfiles.Add(StudentProfile.Provision(actor, "Ніна"));
            await db.SaveChangesAsync();
        }

        await using var log = Log();
        var events = await log.Messages
            .Where(m => m.EventType.EndsWith("StudentProfileProvisioned"))
            .ToListAsync();

        Assert.NotEmpty(events);
        Assert.All(events, m => Assert.Null(m.TenantId));
    }

    [Fact]
    public async Task DrainedEvents_AreClearedFromTheAggregate_SoASecondSaveDoesNotDuplicateThem()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var client = NewClient(tenant);

        await using (var db = Crm())
        {
            db.Clients.Add(client);
            await db.SaveChangesAsync();

            client.Inactivate();
            await db.SaveChangesAsync();
        }

        var events = await EventsForAsync(tenant);

        Assert.Equal(2, events.Count);
        Assert.Contains("ClientCreated", events[0].EventType, StringComparison.Ordinal);
        Assert.Contains("ClientInactivated", events[1].EventType, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EventTheDomainStamped_KeepsTheDomainsMoment_NotTheCommitMoment()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var client = NewClient(tenant);

        var raised = (DateTimeOffset)client.DomainEvents.Single()
            .GetType().GetProperty("OccurredAtUtc")!.GetValue(client.DomainEvents.Single())!;

        await using (var db = Crm())
        {
            db.Clients.Add(client);
            await db.SaveChangesAsync();
        }

        var message = Assert.Single(await EventsForAsync(tenant));
        Assert.Equal(raised, message.OccurredAtUtc, TimeSpan.FromMilliseconds(1));
    }
}

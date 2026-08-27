using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #4618. The claim under test: an event that carries personal data describes ITSELF into the
// projection, in the aggregate's own transaction, and an event that carries none writes nothing there.
// The second half is the control — without it, "a row appeared" is equally consistent with a projector
// that files every event it sees.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class PersonalDataProjectionTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    public PersonalDataProjectionTests(OutboxFixture db) => _db = db;

    private CrmDbContext Crm() => new(new DbContextOptionsBuilder<CrmDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private RelationshipsDbContext Relationships() => new(new DbContextOptionsBuilder<RelationshipsDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    // Counted across the WHOLE table, not one tenant: the aggregate under the control is platform-owned
    // and has no tenant to filter by, so a tenant-scoped count would read zero either way and prove
    // nothing.
    private async Task<int> CountAllRecordsAsync()
    {
        await using var log = Log();
        return await log.PersonalDataRecords.CountAsync();
    }

    private async Task<List<PersonalDataRecord>> RecordsForAsync(TenantId tenant)
    {
        await using var log = Log();
        return await log.PersonalDataRecords
            .Where(r => r.SubjectTenantId == tenant)
            .OrderBy(r => r.Id)
            .ToListAsync();
    }

    private static Client NewClient(TenantId tenant, string email) =>
        Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", email, gdprConsentGiven: true);

    [Fact]
    public async Task CommittedClient_DescribesItselfIntoTheProjection()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var email = $"{Guid.NewGuid():N}@example.com";
        Client client;

        await using (var db = Crm())
        {
            client = NewClient(tenant, email);
            db.Clients.Add(client);
            await db.SaveChangesAsync();
        }

        var record = Assert.Single(await RecordsForAsync(tenant));
        Assert.Equal("crm.client", record.Section);
        Assert.Equal(PersonalDataSubjectKind.Client, record.SubjectKind);
        Assert.Equal(client.Id.Value, record.SubjectId);
        Assert.Equal(tenant, record.SubjectTenantId);
        Assert.Equal(PersonalDataRecordOrigin.Event, record.Origin);

        var fields = JsonSerializer.Deserialize<Dictionary<string, string?>>(record.Fields)!;
        Assert.Equal(email, fields["email"]);
        Assert.Equal("Ніна", fields["first_name"]);
        Assert.True(fields.ContainsKey("created_at"));
    }

    // The control, and it needs one more property than it looks: the event it uses must be one that
    // will STAY undescribed. The first version used ClientInactivated, and an hour later that event was
    // taught to describe itself — the control then failed for the one reason a control must never fail,
    // its own premise having quietly become false.
    //
    // So it uses a platform-owned aggregate from a module that describes nothing, and it asserts the
    // premise out loud first. If somebody later teaches StudentProfileProvisioned to describe itself,
    // this fails saying to pick another event, instead of failing mysteriously about a count.
    [Fact]
    public async Task EventCarryingNoPersonalData_ReachesTheOutboxAndNotTheProjection()
    {
        Assert.False(
            typeof(ICarriesPersonalData).IsAssignableFrom(typeof(StudentProfileProvisioned)),
            $"{nameof(StudentProfileProvisioned)} now describes itself, so it can no longer serve as the "
            + "control for a projector that files everything. Pick an event that describes nothing.");

        var actor = PlatformActorId.New();
        var before = await CountAllRecordsAsync();

        await using (var db = Relationships())
        {
            db.StudentProfiles.Add(StudentProfile.Provision(actor, "Ніна"));
            await db.SaveChangesAsync();
        }

        await using var log = Log();
        var reached = await log.Messages
            // No StringComparison overload here: EF cannot translate it, and the sibling outbox
            // tests use this plain form for the same reason.
            .AnyAsync(m => m.EventType.EndsWith("StudentProfileProvisioned"));

        Assert.True(reached, "the event should still reach the outbox — only the projection is at issue");
        Assert.Equal(before, await CountAllRecordsAsync());
    }

    // Same atomicity claim ADR-0015 makes for the log itself: a record of personal data exists if and
    // only if the change that produced it committed.
    //
    // On its own this one proves nothing, and it is worth saying so rather than letting a later reader
    // count it as evidence: measured by deleting the Project call from the interceptor, the other three
    // tests here go red and THIS ONE STAYS GREEN — "rolled back" is indistinguishable from "never
    // written" when nothing writes. It earns its place only next to them.
    [Fact]
    public async Task RolledBackAggregate_LeavesNoProjectedRecord()
    {
        var tenant = new TenantId(Guid.NewGuid());

        await using (var db = Crm())
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            db.Clients.Add(NewClient(tenant, $"{Guid.NewGuid():N}@example.com"));
            await db.SaveChangesAsync();
            await tx.RollbackAsync();
        }

        Assert.Empty(await RecordsForAsync(tenant));
    }

    // The account is deliberately NOT resolved here: that needs a query, and a query inside
    // SaveChanges runs on a context mid-save. A background pass attaches it.
    [Fact]
    public async Task ClientSubject_IsLeftUnresolvedForTheBackgroundPass()
    {
        var tenant = new TenantId(Guid.NewGuid());

        await using (var db = Crm())
        {
            db.Clients.Add(NewClient(tenant, $"{Guid.NewGuid():N}@example.com"));
            await db.SaveChangesAsync();
        }

        var record = Assert.Single(await RecordsForAsync(tenant));
        Assert.Null(record.ActorId);
    }
}

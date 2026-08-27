using FlowOS.BuildingBlocks.Application.Privacy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Privacy;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #4618. The pass that attaches projected records to the account they belong to, once the interceptor
// has written them naming only a client.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class PersonalDataActorResolverTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public PersonalDataActorResolverTests(OutboxFixture db) => _db = db;

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    // Answers for the clients it was told about, and null for everyone else — the shape of a client
    // nobody ever signed in behind.
    private sealed class Accounts : IPersonalDataSubjectResolver
    {
        private readonly Dictionary<Guid, PlatformActorId> _linked;

        public Accounts(Dictionary<Guid, PlatformActorId> linked) => _linked = linked;

        // Counted PER CLIENT, not in total, and that is not fussiness: the pass is global by design
        // and a batch sweeps up whatever sibling tests left unresolved in the shared fixture database,
        // so a total would measure the rest of the suite rather than this test.
        private readonly Dictionary<Guid, int> _calls = [];

        public int CallsFor(Guid clientId) => _calls.GetValueOrDefault(clientId);

        public Task<PlatformActorId?> ResolveClientAsync(TenantId tenantId, Guid clientId, CancellationToken ct)
        {
            _calls[clientId] = _calls.GetValueOrDefault(clientId) + 1;
            return Task.FromResult(_linked.TryGetValue(clientId, out var actor) ? actor : (PlatformActorId?)null);
        }
    }

    private async Task<Guid> SeedAsync(TenantId tenant, string section)
    {
        var clientId = Guid.NewGuid();
        await using var log = Log();
        log.PersonalDataRecords.Add(PersonalDataRecord.Described(
            PersonalDataSubject.Client(tenant, clientId), section, "{}", DateTimeOffset.UtcNow));
        await log.SaveChangesAsync();
        return clientId;
    }

    private async Task<List<PersonalDataRecord>> RecordsForAsync(TenantId tenant)
    {
        await using var log = Log();
        return await log.PersonalDataRecords
            .Where(r => r.SubjectTenantId == tenant).OrderBy(r => r.Id).ToListAsync();
    }

    [Fact]
    public async Task Resolve_AttachesTheRecordToItsAccount()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var clientId = await SeedAsync(tenant, "crm.client");
        var actor = PlatformActorId.New();

        await using (var log = Log())
        {
            var resolver = new PersonalDataActorResolver(
                log, new Accounts(new() { [clientId] = actor }), TimeProvider.System);
            Assert.Equal(1, await resolver.ResolveAsync(50, CancellationToken.None));
        }

        var record = Assert.Single(await RecordsForAsync(tenant));
        Assert.Equal(actor, record.ActorId);
        Assert.NotNull(record.ActorResolutionAttemptedAtUtc);
    }

    [Fact]
    public async Task Resolve_AsksOncePerClientHoweverManyRecordsItLeft()
    {
        var tenant = new TenantId(Guid.NewGuid());
        var clientId = Guid.NewGuid();
        var actor = PlatformActorId.New();

        await using (var log = Log())
        {
            foreach (var section in new[] { "crm.client", "booking.booking", "payments.order" })
            {
                log.PersonalDataRecords.Add(PersonalDataRecord.Described(
                    PersonalDataSubject.Client(tenant, clientId), section, "{}", DateTimeOffset.UtcNow));
            }
            await log.SaveChangesAsync();
        }

        var accounts = new Accounts(new() { [clientId] = actor });
        await using (var log = Log())
        {
            var resolver = new PersonalDataActorResolver(log, accounts, TimeProvider.System);
            Assert.Equal(3, await resolver.ResolveAsync(50, CancellationToken.None));
        }

        Assert.Equal(1, accounts.CallsFor(clientId));
        Assert.All(await RecordsForAsync(tenant), r => Assert.Equal(actor, r.ActorId));
    }

    [Fact]
    public async Task Resolve_StampsTheAttemptEvenWhenThereIsNoAccount()
    {
        var tenant = new TenantId(Guid.NewGuid());
        await SeedAsync(tenant, "crm.client");

        await using (var log = Log())
        {
            var resolver = new PersonalDataActorResolver(log, new Accounts([]), TimeProvider.System);
            Assert.Equal(0, await resolver.ResolveAsync(50, CancellationToken.None));
        }

        var record = Assert.Single(await RecordsForAsync(tenant));
        Assert.Null(record.ActorId);
        Assert.NotNull(record.ActorResolutionAttemptedAtUtc);
    }

    // THE test for the attempt stamp. Ordered by id alone, the two unresolvable rows below would fill
    // every batch forever and the third would never be looked at — the pass still running, still
    // reporting no error, and permanently no longer catching up.
    [Fact]
    public async Task Resolve_DoesNotLetUnresolvableRecordsStarveTheOnesBehindThem()
    {
        var tenant = new TenantId(Guid.NewGuid());
        await SeedAsync(tenant, "crm.client");
        await SeedAsync(tenant, "crm.client");
        var reachable = await SeedAsync(tenant, "crm.client");
        var actor = PlatformActorId.New();
        var accounts = new Accounts(new() { [reachable] = actor });

        for (var pass = 0; pass < 2; pass++)
        {
            await using var log = Log();
            var resolver = new PersonalDataActorResolver(log, accounts, TimeProvider.System);
            await resolver.ResolveAsync(2, CancellationToken.None);
        }

        var records = await RecordsForAsync(tenant);
        Assert.Equal(actor, Assert.Single(records, r => r.SubjectId == reachable).ActorId);
    }
}

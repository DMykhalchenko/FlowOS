// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Web.CRM;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #11044 — a linked client whose record has no phone gets the account's confirmed one, once. Real Postgres: the claim is about what is READ across every tenant and written back into one
// schema. The Identity side is handed in as a function (the job's own seam), so these tests state which accounts have a confirmed phone and look only at the clients they made; the mark is
// deleted before each run because the table is shared by the fixture's other tests.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class ClientAccountPhoneBackfillJobTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public ClientAccountPhoneBackfillJobTests(OutboxFixture db) => _db = db;

    private CrmDbContext Crm() => new(new DbContextOptionsBuilder<CrmDbContext>().UseNpgsql(_db.ConnectionString).Options);

    private async Task ForgetTheMarkAsync()
    {
        await using var crm = Crm();
        await crm.BackfillRuns.Where(r => r.Name == ClientAccountPhoneBackfillJob.RunName).ExecuteDeleteAsync();
    }

    private async Task<ClientAccountPhoneBackfillResult?> RunAsync(Dictionary<Guid, string> confirmedByAccount)
    {
        await using var crm = Crm();
        return await ClientAccountPhoneBackfillJob.RunAsync(
            crm,
            (ids, _) => Task.FromResult<IReadOnlyDictionary<Guid, string>>(confirmedByAccount.Where(p => ids.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value)),
            new ScopedTenantContextAccessor(),
            TimeProvider.System,
            NullLogger.Instance);
    }

    private async Task<Client> AddAsync(Client client)
    {
        await using var crm = Crm();
        crm.Clients.Add(client);
        await crm.SaveChangesAsync();
        return client;
    }

    private static Client LinkedWithoutPhone(TenantId tenant, PlatformActorId actor)
    {
        var client = Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.test", gdprConsentGiven: true);
        client.Link(actor);
        return client;
    }

    private async Task<(string? Phone, bool FromAccount)> StoredAsync(Client client)
    {
        await using var crm = Crm();
        var row = await crm.Clients.Where(c => c.Id == client.Id).Select(c => new { c.Phone, FromAccount = c.PhoneFromAccount }).SingleAsync();
        return (row.Phone, row.FromAccount);
    }

    [Fact]
    public async Task ALinkedClientWithNoPhone_GetsTheAccountsConfirmedOne_AndNothingElseMoves()
    {
        await ForgetTheMarkAsync();
        var tenant = new TenantId(Guid.NewGuid());
        var actor = PlatformActorId.New();
        var typedActor = PlatformActorId.New();
        var unconfirmedActor = PlatformActorId.New();

        var blank = await AddAsync(LinkedWithoutPhone(tenant, actor));
        var typed = Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.test", "+380501234567", gdprConsentGiven: true);
        typed.Link(typedActor);
        await AddAsync(typed);
        var unconfirmed = await AddAsync(LinkedWithoutPhone(tenant, unconfirmedActor));
        var unlinked = await AddAsync(Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.test", gdprConsentGiven: true));

        var result = await RunAsync(new Dictionary<Guid, string>
        {
            [actor.Value] = "+380671112233",
            [typedActor.Value] = "+380931112233",
        });

        Assert.NotNull(result);
        Assert.Equal(("+380671112233", true), await StoredAsync(blank));
        Assert.Equal(("+380501234567", false), await StoredAsync(typed));   // a number the space typed is never overwritten
        Assert.Equal((null, false), await StoredAsync(unconfirmed));        // no confirmed phone handed in: nothing is carried
        Assert.Equal((null, false), await StoredAsync(unlinked));
        Assert.True(result!.Filled >= 1 && result.Scanned >= 3, result.ToString());
    }

    [Fact]
    public async Task ASecondRun_ChangesNothing_EvenWhenTheAccountHasAPhoneByNow()
    {
        await ForgetTheMarkAsync();
        var tenant = new TenantId(Guid.NewGuid());
        var actor = PlatformActorId.New();
        var late = await AddAsync(LinkedWithoutPhone(tenant, actor));
        await RunAsync([]);
        Assert.Null((await StoredAsync(late)).Phone);

        var second = await RunAsync(new Dictionary<Guid, string> { [actor.Value] = "+380671112233" });

        Assert.Null(second);   // the mark stops it: nothing was read, nothing written
        Assert.Null((await StoredAsync(late)).Phone);
    }

    [Fact]
    public async Task TheControl_WithoutTheMark_TheSameClientIsFilled()
    {
        await ForgetTheMarkAsync();
        var tenant = new TenantId(Guid.NewGuid());
        var actor = PlatformActorId.New();
        var late = await AddAsync(LinkedWithoutPhone(tenant, actor));
        await RunAsync([]);
        await ForgetTheMarkAsync();

        var again = await RunAsync(new Dictionary<Guid, string> { [actor.Value] = "+380671112233" });

        Assert.NotNull(again);
        Assert.Equal("+380671112233", (await StoredAsync(late)).Phone);
    }
}

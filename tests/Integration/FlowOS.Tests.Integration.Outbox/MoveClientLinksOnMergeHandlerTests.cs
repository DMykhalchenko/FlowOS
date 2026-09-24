// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #6091, DEC-137 §4/§6 — against a real Postgres, including the uq_clients_tenant_linked_actor
// partial unique index the unit-test fakes cannot exercise.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class MoveClientLinksOnMergeHandlerTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public MoveClientLinksOnMergeHandlerTests(OutboxFixture db) => _db = db;

    private CrmDbContext Db() => new(new DbContextOptionsBuilder<CrmDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    // DEC-137 §4: "the retired actor may be linked from more than one tenant's CRM" — resolves to
    // the survivor in every tenant it was linked in.
    [Fact]
    public async Task LinkedAcrossTwoTenants_ResolvesToTheSurvivorInBoth()
    {
        var survivorActorId = PlatformActorId.New();
        var retiredActorId = PlatformActorId.New();
        var tenantA = new TenantId(Guid.NewGuid());
        var tenantB = new TenantId(Guid.NewGuid());

        await using (var db = Db())
        {
            db.Clients.Add(Client.CreateLinked(tenantA, retiredActorId, "a@example.com"));
            db.Clients.Add(Client.CreateLinked(tenantB, retiredActorId, "b@example.com"));
            await db.SaveChangesAsync();
        }

        await using (var write = Db())
        {
            var handler = new MoveClientLinksOnMergeHandler(new ClientRepository(write));
            await handler.HandleAsync(
                new MoveClientLinksOnMergeCommand(survivorActorId.Value, retiredActorId.Value), CancellationToken.None);
        }

        await using var read = Db();
        Assert.True(await read.Clients.AnyAsync(c => c.TenantId == tenantA && c.LinkedActorId == survivorActorId));
        Assert.True(await read.Clients.AnyAsync(c => c.TenantId == tenantB && c.LinkedActorId == survivorActorId));
        Assert.False(await read.Clients.AnyAsync(c => c.LinkedActorId == retiredActorId));
    }

    // A per-tenant conflict must not violate uq_clients_tenant_linked_actor — the handler refuses
    // rather than let Postgres reject the write.
    [Fact]
    public async Task BothAccountsLinkedInSameTenant_RefusesWithoutViolatingTheUniqueIndex()
    {
        var survivorActorId = PlatformActorId.New();
        var retiredActorId = PlatformActorId.New();
        var tenant = new TenantId(Guid.NewGuid());

        await using (var db = Db())
        {
            db.Clients.Add(Client.CreateLinked(tenant, survivorActorId, "survivor@example.com"));
            db.Clients.Add(Client.CreateLinked(tenant, retiredActorId, "retired@example.com"));
            await db.SaveChangesAsync();
        }

        await using (var write = Db())
        {
            var handler = new MoveClientLinksOnMergeHandler(new ClientRepository(write));
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
                new MoveClientLinksOnMergeCommand(survivorActorId.Value, retiredActorId.Value), CancellationToken.None));
            Assert.Equal("crm.client_link_conflict_on_merge", ex.Message);
        }

        await using var read = Db();
        Assert.True(await read.Clients.AnyAsync(c => c.TenantId == tenant && c.LinkedActorId == retiredActorId));
    }
}

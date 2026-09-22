// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>
/// #5879 second slice — the per-probe non-zero control the spec's registry-completeness test names.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class CrmClientEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public CrmClientEmptinessProbeTests(OutboxFixture db) => _db = db;

    private CrmDbContext Db() => new(new DbContextOptionsBuilder<CrmDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForAnActorLinkedToAClient()
    {
        var actorId = PlatformActorId.New();
        var client = Client.CreateLinked(new TenantId(Guid.NewGuid()), actorId, "person@example.com");

        await using (var db = Db())
        {
            db.Clients.Add(client);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new CrmClientEmptinessProbe(read).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoLinkedClient()
    {
        await using var read = Db();
        var answer = await new CrmClientEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}

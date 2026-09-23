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

/// <summary>#6064 — the per-probe non-zero control the spec's registry-completeness test names.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class ClientInvitationEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public ClientInvitationEmptinessProbeTests(OutboxFixture db) => _db = db;

    private CrmDbContext Db() => new(new DbContextOptionsBuilder<CrmDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForAnActorWhoAcceptedAnInvitation()
    {
        var actorId = PlatformActorId.New();
        var tenantId = new TenantId(Guid.NewGuid());
        var client = Client.Create(tenantId, "First", "Last", "client@example.com", gdprConsentGiven: true);
        var invitation = ClientInvitation.Issue(tenantId, client.Id, DateTimeOffset.UtcNow);
        invitation.Accept(actorId, DateTimeOffset.UtcNow);

        await using (var db = Db())
        {
            db.Clients.Add(client);
            db.ClientInvitations.Add(invitation);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new ClientInvitationEmptinessProbe(read).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoAcceptedInvitation()
    {
        await using var read = Db();
        var answer = await new ClientInvitationEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}

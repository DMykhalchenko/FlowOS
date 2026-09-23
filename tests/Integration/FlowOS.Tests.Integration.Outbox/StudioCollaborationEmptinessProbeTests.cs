// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#6078 — the per-probe non-zero control the registry-completeness test names.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class StudioCollaborationEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public StudioCollaborationEmptinessProbeTests(OutboxFixture db) => _db = db;

    private PractitionerDbContext Db() => new(new DbContextOptionsBuilder<PractitionerDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForTheInvitedPractitioner()
    {
        var practitionerActorId = PlatformActorId.New();
        var tenantId = TenantId.New();
        var collaboration = StudioCollaboration.Invite(
            tenantId, practitionerActorId, PractitionerProfileId.New(), CollaborationParty.Studio(tenantId));

        await using (var db = Db())
        {
            db.StudioCollaborations.Add(collaboration);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new StudioCollaborationEmptinessProbe(read).ProbeAsync(practitionerActorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoCollaboration()
    {
        await using var read = Db();
        var answer = await new StudioCollaborationEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#6078 — the per-probe non-zero control the registry-completeness test names.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class FollowEdgeEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public FollowEdgeEmptinessProbeTests(OutboxFixture db) => _db = db;

    private RelationshipsDbContext Db() => new(new DbContextOptionsBuilder<RelationshipsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForTheFollower()
    {
        var follower = PlatformActorId.New();

        await using (var db = Db())
        {
            db.FollowEdges.Add(FollowEdge.Open(follower, PlatformActorId.New()));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new FollowEdgeEmptinessProbe(read).ProbeAsync(follower, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForTheFollowedActor()
    {
        // Followed is a FollowedRef, not necessarily an actor (ADR-0016) — the probe deliberately only
        // reads FollowerId, so being followed alone must not read as this actor's own data.
        var followed = PlatformActorId.New();

        await using (var db = Db())
        {
            db.FollowEdges.Add(FollowEdge.Open(PlatformActorId.New(), followed));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new FollowEdgeEmptinessProbe(read).ProbeAsync(followed, default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnUninvolvedActor()
    {
        await using var read = Db();
        var answer = await new FollowEdgeEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}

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
public sealed class FollowBlockEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public FollowBlockEmptinessProbeTests(OutboxFixture db) => _db = db;

    private RelationshipsDbContext Db() => new(new DbContextOptionsBuilder<RelationshipsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForTheBlocker()
    {
        var blocker = PlatformActorId.New();

        await using (var db = Db())
        {
            db.FollowBlocks.Add(FollowBlock.Open(blocker, PlatformActorId.New()));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new FollowBlockEmptinessProbe(read).ProbeAsync(blocker, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsNonZero_ForTheBlockedActor()
    {
        var blocked = PlatformActorId.New();

        await using (var db = Db())
        {
            db.FollowBlocks.Add(FollowBlock.Open(PlatformActorId.New(), blocked));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new FollowBlockEmptinessProbe(read).ProbeAsync(blocked, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnUninvolvedActor()
    {
        await using var read = Db();
        var answer = await new FollowBlockEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}

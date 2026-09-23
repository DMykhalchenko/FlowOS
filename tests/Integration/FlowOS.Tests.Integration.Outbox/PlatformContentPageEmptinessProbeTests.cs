// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using FlowOS.Modules.ContentHub.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#6064 — the per-probe non-zero control the spec's registry-completeness test names.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class PlatformContentPageEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public PlatformContentPageEmptinessProbeTests(OutboxFixture db) => _db = db;

    private ContentHubPlatformDbContext Db() => new(new DbContextOptionsBuilder<ContentHubPlatformDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForAnActorWhoAuthoredAPage()
    {
        var actorId = PlatformActorId.New();
        var page = PlatformContentPage.Create(actorId, Slug.Create("about"), "About", DateTimeOffset.UtcNow);

        await using (var db = Db())
        {
            db.PlatformContentPages.Add(page);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new PlatformContentPageEmptinessProbe(read).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoAuthoredPage()
    {
        await using var read = Db();
        var answer = await new PlatformContentPageEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}

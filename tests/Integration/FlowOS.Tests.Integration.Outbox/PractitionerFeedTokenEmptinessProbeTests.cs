// SPDX-License-Identifier: Apache-2.0
using System.Buffers.Text;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Feeds;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#6078 — the per-probe non-zero control the registry-completeness test names.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class PractitionerFeedTokenEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public PractitionerFeedTokenEmptinessProbeTests(OutboxFixture db) => _db = db;

    private PractitionerDbContext Db() => new(new DbContextOptionsBuilder<PractitionerDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private static FeedTokenValue NewTokenValue() => FeedTokenValue.From(Base64Url.EncodeToString(Guid.NewGuid().ToByteArray().Concat(Guid.NewGuid().ToByteArray()).ToArray()));

    [Fact]
    public async Task ReturnsNonZero_ForAnActorWithAFeedToken()
    {
        var actorId = PlatformActorId.New();

        await using (var db = Db())
        {
            db.PractitionerFeedTokens.Add(PractitionerFeedToken.Issue(
                actorId, FeedKind.PublicCalendar, NewTokenValue(), DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new PractitionerFeedTokenEmptinessProbe(read).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoFeedToken()
    {
        await using var read = Db();
        var answer = await new PractitionerFeedTokenEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}

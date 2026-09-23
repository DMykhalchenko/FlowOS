// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Infrastructure.Persistence;
using FlowOS.Modules.Messenger.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#6064 — the per-probe non-zero control the spec's registry-completeness test names.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class MessengerLinkCodeEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public MessengerLinkCodeEmptinessProbeTests(OutboxFixture db) => _db = db;

    private MessengerDbContext Db() => new(new DbContextOptionsBuilder<MessengerDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForAnActorWithAnIssuedCode()
    {
        var actorId = PlatformActorId.New();
        var code = MessengerLinkCode.Issue(
            new TenantId(Guid.NewGuid()), actorId, MessengerSurface.Facebook, "code-1", DateTimeOffset.UtcNow);

        await using (var db = Db())
        {
            db.MessengerLinkCodes.Add(code);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new MessengerLinkCodeEmptinessProbe(read).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoCode()
    {
        await using var read = Db();
        var answer = await new MessengerLinkCodeEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using FlowOS.Modules.Messenger.Infrastructure.Persistence;
using FlowOS.Modules.Messenger.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#6064 — the per-probe non-zero control the spec's registry-completeness test names.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class MessengerIdentityBindingEmptinessProbeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public MessengerIdentityBindingEmptinessProbeTests(OutboxFixture db) => _db = db;

    private MessengerDbContext Db() => new(new DbContextOptionsBuilder<MessengerDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForAnActorWithAnActiveBinding()
    {
        var actorId = PlatformActorId.New();
        var binding = MessengerIdentityBinding.CreateActive(
            new TenantId(Guid.NewGuid()), new MetaPageId("page-1"), "psid-1", MessengerSurface.Facebook,
            actorId, displayName: null, localeCode: null);

        await using (var db = Db())
        {
            db.MessengerIdentityBindings.Add(binding);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new MessengerIdentityBindingEmptinessProbe(read).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoBinding()
    {
        await using var read = Db();
        var answer = await new MessengerIdentityBindingEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}

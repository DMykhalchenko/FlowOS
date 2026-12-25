// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using FlowOS.Modules.Telegram.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Telegram;

/// <summary>#6064 — the per-probe non-zero control the spec's registry-completeness test names.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(TelegramPostgresCollection.Name)]
public sealed class TelegramAnnouncementChannelEmptinessProbeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"tg_channel_emptiness_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = Db();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private TelegramDbContext Db() =>
        new(new DbContextOptionsBuilder<TelegramDbContext>().UseNpgsql(_connectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForAnActorWhoRegisteredAChannel()
    {
        var actorId = PlatformActorId.New();
        var channel = TelegramAnnouncementChannel.Register(
            new TenantId(Guid.NewGuid()), 999L, chatTitle: null, actorId, DateTimeOffset.UtcNow);

        await using (var db = Db())
        {
            db.TelegramAnnouncementChannels.Add(channel);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new TelegramAnnouncementChannelEmptinessProbe(read).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsNonZero_ForAnActorWhoRevokedAChannel()
    {
        var registrant = PlatformActorId.New();
        var revoker = PlatformActorId.New();
        var channel = TelegramAnnouncementChannel.Register(
            new TenantId(Guid.NewGuid()), 998L, chatTitle: null, registrant, DateTimeOffset.UtcNow);
        channel.Revoke(revoker, "no longer needed", DateTimeOffset.UtcNow);

        await using (var db = Db())
        {
            db.TelegramAnnouncementChannels.Add(channel);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new TelegramAnnouncementChannelEmptinessProbe(read).ProbeAsync(revoker, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoChannel()
    {
        await using var read = Db();
        var answer = await new TelegramAnnouncementChannelEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}

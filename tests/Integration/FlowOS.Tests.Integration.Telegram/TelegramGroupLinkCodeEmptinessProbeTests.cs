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
public sealed class TelegramGroupLinkCodeEmptinessProbeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"tg_groupcode_emptiness_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = Db();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private TelegramDbContext Db() =>
        new(new DbContextOptionsBuilder<TelegramDbContext>().UseNpgsql(_connectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForAnActorWhoIssuedACode()
    {
        var actorId = PlatformActorId.New();
        var code = TelegramGroupLinkCode.Issue(new TenantId(Guid.NewGuid()), actorId, "code-1", DateTimeOffset.UtcNow);

        await using (var db = Db())
        {
            db.TelegramGroupLinkCodes.Add(code);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new TelegramGroupLinkCodeEmptinessProbe(read).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoIssuedCode()
    {
        await using var read = Db();
        var answer = await new TelegramGroupLinkCodeEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}

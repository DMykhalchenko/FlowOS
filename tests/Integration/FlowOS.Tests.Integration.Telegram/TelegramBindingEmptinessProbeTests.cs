// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using FlowOS.Modules.Telegram.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Telegram;

/// <summary>
/// #5879 second slice — the per-probe non-zero control the spec's registry-completeness test names. An
/// ISSUED-but-not-activated binding counts as data, unlike the duplicates report (which counts only
/// active bindings): the probe answers "does the platform hold anything about this person", not "is a
/// binding currently in effect".
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(TelegramPostgresCollection.Name)]
public sealed class TelegramBindingEmptinessProbeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 9, 22, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"tg_emptiness_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = Db();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private TelegramDbContext Db() =>
        new(new DbContextOptionsBuilder<TelegramDbContext>().UseNpgsql(_connectionString).Options);

    [Fact]
    public async Task ReturnsNonZero_ForAnActorWithAnIssuedBinding()
    {
        var actorId = PlatformActorId.New();
        var binding = PlatformTelegramBinding.Issue(actorId, PlatformTelegramBinding.NewCode(), Now);

        await using (var db = Db())
        {
            db.PlatformTelegramBindings.Add(binding);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var answer = await new TelegramBindingEmptinessProbe(read).ProbeAsync(actorId, default);

        Assert.Equal(ProbeAnswer.NonZero, answer);
    }

    [Fact]
    public async Task ReturnsZero_ForAnActorWithNoBinding()
    {
        await using var read = Db();
        var answer = await new TelegramBindingEmptinessProbe(read).ProbeAsync(PlatformActorId.New(), default);

        Assert.Equal(ProbeAnswer.Zero, answer);
    }
}

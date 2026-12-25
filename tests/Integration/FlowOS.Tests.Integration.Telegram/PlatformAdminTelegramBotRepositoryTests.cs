// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using FlowOS.Modules.Telegram.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Telegram;

/// <summary>
/// #6029 — the operator's cross-tenant bot read against a real database. A fake repository cannot fail on a
/// value-converted <c>TenantId</c> predicate or on the conditional projection, and cannot show that one studio's
/// bot is never returned for another.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(TelegramPostgresCollection.Name)]
public sealed class PlatformAdminTelegramBotRepositoryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 9, 3, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"tg_admin_bot_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = Db();
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private TelegramDbContext Db() =>
        new(new DbContextOptionsBuilder<TelegramDbContext>().UseNpgsql(_connectionString).Options);

    private async Task<TelegramBotConfig> SeedAsync(TenantId tenant, bool disabledAt = false)
    {
        var config = TelegramBotConfig.Create(
            tenant, $"wh-{Guid.NewGuid():N}", "secret-value", "bot-token-value", "uk", ["start"], Now);
        if (disabledAt)
            config.Disable(Now.AddDays(2));

        await using var db = Db();
        db.TelegramBotConfigs.Add(config);
        await db.SaveChangesAsync();
        return config;
    }

    private async Task<Modules.Telegram.Application.PlatformAdmin.StudioTelegramBot?> ReadAsync(TenantId tenant)
    {
        await using var db = Db();
        return await new PlatformAdminTelegramBotRepository(db).FindForStudioAsync(tenant.Value, default);
    }

    [Fact]
    public async Task FindForStudio_AnEnabledBot_ReportsEnabled_WithItsConfiguredDate_AndNoDisabledDate()
    {
        var studio = TenantId.New();
        await SeedAsync(studio);
        await SeedAsync(TenantId.New(), disabledAt: true);

        var bot = await ReadAsync(studio);

        Assert.NotNull(bot);
        Assert.True(bot.IsEnabled);
        Assert.Equal(Now, bot.ConfiguredAtUtc);
        Assert.Null(bot.DisabledAtUtc);
    }

    [Fact]
    public async Task FindForStudio_ADisabledBot_ReportsWhenItWasDisabled()
    {
        var studio = TenantId.New();
        await SeedAsync(studio, disabledAt: true);

        var bot = await ReadAsync(studio);

        Assert.NotNull(bot);
        Assert.False(bot.IsEnabled);
        Assert.Equal(Now, bot.ConfiguredAtUtc);
        Assert.Equal(Now.AddDays(2), bot.DisabledAtUtc);
    }

    [Fact]
    public async Task FindForStudio_NeverReturnsAnotherStudiosBot()
    {
        await SeedAsync(TenantId.New());

        Assert.Null(await ReadAsync(TenantId.New()));
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Telegram;

// #1907 — TelegramDbContext must build against the InMemory provider, the way PlatformDbContext and
// RelationshipsDbContext already do in several FlowOS.Tests.Integration.Web suites (PhoneRecoveryDoorTests
// et al. swap the real DbContext for an in-memory one). EnabledCommands' Postgres-only "text[]" column
// type used to make model build throw for every test that resolved this context, not only ones touching
// that property.
public sealed class TelegramDbContextInMemoryModelTests
{
    private static TelegramDbContext CreateContext(string dbName) =>
        new(new DbContextOptionsBuilder<TelegramDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options);

    [Fact]
    public void ModelBuilds_AgainstInMemoryProvider()
    {
        using var ctx = CreateContext(nameof(ModelBuilds_AgainstInMemoryProvider));

        // EnsureCreated forces model build; the bug threw ArgumentException here before any query ran.
        ctx.Database.EnsureCreated();
    }

    [Fact]
    public async Task EnabledCommands_RoundTripsThroughInMemoryProvider()
    {
        var dbName = nameof(EnabledCommands_RoundTripsThroughInMemoryProvider);
        var tenant = TenantId.New();
        var config = TelegramBotConfig.Create(
            tenant,
            webhookToken: "token",
            webhookSecret: "secret",
            botToken: "bot-token",
            defaultLocale: "en",
            enabledCommands: ["start", "help"],
            now: DateTimeOffset.UtcNow);

        await using (var ctx = CreateContext(dbName))
        {
            ctx.TelegramBotConfigs.Add(config);
            await ctx.SaveChangesAsync();
        }

        await using var readCtx = CreateContext(dbName);
        var loaded = await readCtx.TelegramBotConfigs.SingleAsync(x => x.Id == config.Id);

        Assert.Equal(["start", "help"], loaded.EnabledCommands);
    }
}

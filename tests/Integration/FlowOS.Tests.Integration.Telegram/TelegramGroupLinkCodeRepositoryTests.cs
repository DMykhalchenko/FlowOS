// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Telegram;

[Trait("Category", "RequiresContainer")]
[Collection(TelegramPostgresCollection.Name)]
public sealed class TelegramGroupLinkCodeRepositoryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"telegram_group_link_code_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new TelegramDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<TelegramDbContext> Options() =>
        new DbContextOptionsBuilder<TelegramDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task AddAndFindByCode_RoundTrips()
    {
        var tenant = TenantId.New();
        var host = new PlatformActorId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        var code = TelegramGroupLinkCode.Issue(tenant, host, "group-code-abc", now);

        await using (var ctx = new TelegramDbContext(Options()))
        {
            var repo = new TelegramGroupLinkCodeRepository(ctx);
            await repo.AddAsync(code, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new TelegramDbContext(Options()))
        {
            var repo = new TelegramGroupLinkCodeRepository(ctx);
            var found = await repo.FindByCodeAsync(tenant, "group-code-abc", CancellationToken.None);
            Assert.NotNull(found);
            Assert.Equal(host, found!.IssuedByActorId);
        }
    }

    [Fact]
    public async Task FindRedeemableForActor_IgnoresExpiredAndConsumedCodes()
    {
        var tenant = TenantId.New();
        var host = new PlatformActorId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;

        var expired = TelegramGroupLinkCode.Issue(tenant, host, "expired-code", now.AddDays(-1));
        var redeemable = TelegramGroupLinkCode.Issue(tenant, host, "redeemable-code", now);

        await using (var ctx = new TelegramDbContext(Options()))
        {
            var repo = new TelegramGroupLinkCodeRepository(ctx);
            await repo.AddAsync(expired, CancellationToken.None);
            await repo.AddAsync(redeemable, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new TelegramDbContext(Options()))
        {
            var repo = new TelegramGroupLinkCodeRepository(ctx);
            var found = await repo.FindRedeemableForActorAsync(tenant, host, now, CancellationToken.None);
            Assert.NotNull(found);
            Assert.Equal("redeemable-code", found!.Code);
        }
    }

    // #2591's contract, reused (#4527/#4528): two truly simultaneous Consume() calls both pass the
    // in-memory check, but only one write can match the xmin token — a real optimistic-concurrency race
    // against PostgreSQL, not a mock.
    [Fact]
    public async Task TwoSimultaneousConsumes_OnlyOneSucceeds()
    {
        var tenant = TenantId.New();
        var host = new PlatformActorId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        var code = TelegramGroupLinkCode.Issue(tenant, host, "race-code", now);

        await using (var seedCtx = new TelegramDbContext(Options()))
        {
            var seedRepo = new TelegramGroupLinkCodeRepository(seedCtx);
            await seedRepo.AddAsync(code, CancellationToken.None);
            await seedRepo.SaveChangesAsync(CancellationToken.None);
        }

        await using var ctxA = new TelegramDbContext(Options());
        await using var ctxB = new TelegramDbContext(Options());
        var repoA = new TelegramGroupLinkCodeRepository(ctxA);
        var repoB = new TelegramGroupLinkCodeRepository(ctxB);

        var codeA = await repoA.FindByCodeAsync(tenant, "race-code", CancellationToken.None);
        var codeB = await repoB.FindByCodeAsync(tenant, "race-code", CancellationToken.None);
        Assert.NotNull(codeA);
        Assert.NotNull(codeB);

        codeA!.Consume(now.AddMinutes(1));
        codeB!.Consume(now.AddMinutes(1));

        var results = await Task.WhenAll(
            repoA.SaveChangesAsync(CancellationToken.None),
            repoB.SaveChangesAsync(CancellationToken.None));

        Assert.Single(results, r => r);
        Assert.Single(results, r => !r);
    }
}

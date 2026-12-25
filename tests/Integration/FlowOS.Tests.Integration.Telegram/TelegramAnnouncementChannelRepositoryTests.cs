// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Telegram;

// #4528 — round-trips through a real PostgreSQL database, not InMemory, because the behaviour under
// test IS the database: the partial unique index on telegram_chat_id is what actually enforces "one
// group serves at most one tenant", and InMemory has no concept of a partial index at all.
[Trait("Category", "RequiresContainer")]
[Collection(TelegramPostgresCollection.Name)]
public sealed class TelegramAnnouncementChannelRepositoryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"telegram_announcement_channel_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new TelegramDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<TelegramDbContext> Options() =>
        new DbContextOptionsBuilder<TelegramDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task AddAndFindActiveByChatId_RoundTrips()
    {
        var tenant = TenantId.New();
        var host = new PlatformActorId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        var channel = TelegramAnnouncementChannel.Register(tenant, 12345L, "Studio Chat", host, now);

        await using (var ctx = new TelegramDbContext(Options()))
        {
            var repo = new TelegramAnnouncementChannelRepository(ctx);
            await repo.AddAsync(channel, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new TelegramDbContext(Options()))
        {
            var repo = new TelegramAnnouncementChannelRepository(ctx);
            var found = await repo.FindActiveByChatIdAsync(tenant, 12345L, CancellationToken.None);
            Assert.NotNull(found);
            Assert.Equal("Studio Chat", found!.ChatTitle);
            Assert.Equal(TelegramAnnouncementChannelStatus.Active, found.Status);
        }
    }

    [Fact]
    public async Task FindActiveByChatId_DoesNotSeeARevokedChannel()
    {
        var tenant = TenantId.New();
        var host = new PlatformActorId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        var channel = TelegramAnnouncementChannel.Register(tenant, 777L, "Old Chat", host, now);
        channel.Revoke(host, "no longer used", now.AddMinutes(1));

        await using (var ctx = new TelegramDbContext(Options()))
        {
            var repo = new TelegramAnnouncementChannelRepository(ctx);
            await repo.AddAsync(channel, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new TelegramDbContext(Options()))
        {
            var repo = new TelegramAnnouncementChannelRepository(ctx);
            var found = await repo.FindActiveByChatIdAsync(tenant, 777L, CancellationToken.None);
            Assert.Null(found);
        }
    }

    [Fact]
    public async Task ListByTenant_ReturnsBothActiveAndRevoked()
    {
        var tenant = TenantId.New();
        var host = new PlatformActorId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        var active = TelegramAnnouncementChannel.Register(tenant, 1L, "A", host, now);
        var revoked = TelegramAnnouncementChannel.Register(tenant, 2L, "B", host, now);
        revoked.Revoke(host, "closed", now.AddMinutes(1));

        await using (var ctx = new TelegramDbContext(Options()))
        {
            var repo = new TelegramAnnouncementChannelRepository(ctx);
            await repo.AddAsync(active, CancellationToken.None);
            await repo.AddAsync(revoked, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new TelegramDbContext(Options()))
        {
            var repo = new TelegramAnnouncementChannelRepository(ctx);
            var all = await repo.ListByTenantAsync(tenant, CancellationToken.None);
            Assert.Equal(2, all.Count);
        }
    }

    // #4528 DoD — "a concurrent-registration race test for two simultaneous Register+persist attempts
    // on the same TelegramChatId, mirroring TelegramLinkCode's #2591 concurrent-redemption precedent,
    // asserting the DB unique index (not application logic) is what rejects the loser." This is a
    // genuine INSERT collision (not #2591's UPDATE/xmin race), so the loser fails with a unique-
    // constraint violation on save, not a DbUpdateConcurrencyException.
    [Fact]
    public async Task TwoSimultaneousRegistrationsOfTheSameChat_OnlyOneWins()
    {
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        var hostA = new PlatformActorId(Guid.NewGuid());
        var hostB = new PlatformActorId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        const long contestedChatId = 999999L;

        var channelA = TelegramAnnouncementChannel.Register(tenantA, contestedChatId, "A's claim", hostA, now);
        var channelB = TelegramAnnouncementChannel.Register(tenantB, contestedChatId, "B's claim", hostB, now);

        await using var ctxA = new TelegramDbContext(Options());
        await using var ctxB = new TelegramDbContext(Options());
        var repoA = new TelegramAnnouncementChannelRepository(ctxA);
        var repoB = new TelegramAnnouncementChannelRepository(ctxB);

        await repoA.AddAsync(channelA, CancellationToken.None);
        await repoB.AddAsync(channelB, CancellationToken.None);

        // Neither handler's own defensive FindActiveByChatIdAsync check ran here — this test goes
        // straight for the insert race the index exists to guard, not the ordinary refused-cleanly path
        // ConfirmTelegramAnnouncementChannelHandlerTests already covers.
        var results = await Task.WhenAll(
            SaveAndCaptureOutcome(repoA),
            SaveAndCaptureOutcome(repoB));

        Assert.Single(results, r => r);
        Assert.Single(results, r => !r);

        await using var verifyCtx = new TelegramDbContext(Options());
        var verifyRepo = new TelegramAnnouncementChannelRepository(verifyCtx);
        var survivors = await verifyCtx.TelegramAnnouncementChannels
            .Where(c => c.TelegramChatId == contestedChatId)
            .ToListAsync();
        Assert.Single(survivors);
    }

    private static async Task<bool> SaveAndCaptureOutcome(TelegramAnnouncementChannelRepository repo)
    {
        try
        {
            await repo.SaveChangesAsync(CancellationToken.None);
            return true;
        }
        catch (DbUpdateException)
        {
            // The partial unique index on telegram_chat_id WHERE status = 'Active' rejected the loser
            // with a Postgres 23505 unique-violation, wrapped by EF as DbUpdateException — never an
            // application-level check, which is exactly what this test asserts.
            return false;
        }
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Telegram;

// #11449 against a real database: the Telegram lists an operator or a host reads. The heap keeps the order of insertion, so rows are saved one at a time AGAINST the order the
// read must give — a read with no order of its own then answers the wrong way round.
[Trait("Category", "RequiresContainer")]
[Collection(TelegramPostgresCollection.Name)]
public sealed class TelegramListOrderTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset At = new(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"telegram_list_order_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new TelegramDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<TelegramDbContext> Options() =>
        new DbContextOptionsBuilder<TelegramDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task TheChannelsOfAStudio_RegisteredAtOneInstant_ReadTheIdAfterTheTime()
    {
        var tenant = TenantId.New();
        var host = PlatformActorId.New();
        var channels = Enumerable.Range(0, 4).Select(i => TelegramAnnouncementChannel.Register(tenant, 1000L + i, $"Chat {i}", host, At)).ToList();
        foreach (var channel in channels.OrderByDescending(c => c.Id.Value.ToString(), StringComparer.Ordinal))
        {
            await using var write = new TelegramDbContext(Options());
            await new TelegramAnnouncementChannelRepository(write).AddAsync(channel, CancellationToken.None);
            await write.SaveChangesAsync();
        }

        await using var read = new TelegramDbContext(Options());
        var byTheDatabase = await read.TelegramAnnouncementChannels.Where(c => c.TenantId == tenant).OrderByDescending(c => c.RegisteredAtUtc).ThenBy(c => c.Id).Select(c => c.Id).ToListAsync();
        var found = await new TelegramAnnouncementChannelRepository(read).ListByTenantAsync(tenant, CancellationToken.None);

        Assert.Equal(byTheDatabase, found.Select(c => c.Id));
    }

    [Fact]
    public async Task TheDuplicateTelegramUsers_ReadByUserAndByActivation_NotInTheOrderOfTheTable()
    {
        // Saved with the HIGHER Telegram user first and, inside a user, the LATER activation first.
        var inserted = new List<(long User, int Minute)> { (900L, 3), (900L, 2), (900L, 1), (100L, 3), (100L, 2), (100L, 1) };
        var actorOf = new Dictionary<(long, int), Guid>();
        foreach (var (user, minute) in inserted)
        {
            var actor = PlatformActorId.New();
            actorOf[(user, minute)] = actor.Value;
            var binding = PlatformTelegramBinding.Issue(actor, $"code-{user}-{minute}", At);
            binding.Activate(user, user, At.AddMinutes(minute));
            await using var write = new TelegramDbContext(Options());
            write.PlatformTelegramBindings.Add(binding);
            await write.SaveChangesAsync();
        }

        await using var read = new TelegramDbContext(Options());
        var found = await new PlatformTelegramBindingAdminReader(read).ListUsersActiveUnderMultipleActorsAsync(CancellationToken.None);

        Assert.Equal([100L, 900L], found.Select(g => g.TelegramUserId));
        foreach (var group in found)
            Assert.Equal([actorOf[(group.TelegramUserId, 1)], actorOf[(group.TelegramUserId, 2)], actorOf[(group.TelegramUserId, 3)]], group.Bindings.Select(b => b.ActorId));
    }
}

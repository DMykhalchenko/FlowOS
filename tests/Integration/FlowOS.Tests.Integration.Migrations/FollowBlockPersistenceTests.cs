using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #2190 (TRC-FOLLOW-001 §4): FollowBlock round-trips and the "who blocks this actor" query — which
// the feed projection uses to suppress a blocker's Intents — translates and is directed.
[Trait("Category", "RequiresContainer")]
public sealed class FollowBlockPersistenceTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("flowos_follow_block_test")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();
    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    private DbContextOptions<RelationshipsDbContext> Options() =>
        new DbContextOptionsBuilder<RelationshipsDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

    [Fact]
    public async Task FollowBlock_RoundTripsAndResolvesBlockersDirectionally()
    {
        await using (var ctx = new RelationshipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var blocker = new PlatformActorId(Guid.NewGuid());
        var blocked = new PlatformActorId(Guid.NewGuid());

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            ctx.FollowBlocks.Add(FollowBlock.Open(blocker, blocked));
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            // Actors blocking `blocked` include `blocker`...
            var blockers = await ctx.FollowBlocks
                .Where(e => e.BlockedId == blocked)
                .Select(e => e.BlockerId)
                .ToListAsync();
            Assert.Contains(blocker, blockers);

            // ...but the relation is directed: `blocker` is not blocked by `blocked`.
            var reverse = await ctx.FollowBlocks
                .Where(e => e.BlockedId == blocker)
                .Select(e => e.BlockerId)
                .ToListAsync();
            Assert.Empty(reverse);
        }
    }

    [Fact]
    public async Task DuplicateBlockPair_ViolatesUniqueIndex()
    {
        await using (var ctx = new RelationshipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var blocker = new PlatformActorId(Guid.NewGuid());
        var blocked = new PlatformActorId(Guid.NewGuid());

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            ctx.FollowBlocks.Add(FollowBlock.Open(blocker, blocked));
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            ctx.FollowBlocks.Add(FollowBlock.Open(blocker, blocked));
            await Assert.ThrowsAnyAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
        }
    }
}

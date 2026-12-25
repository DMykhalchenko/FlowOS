using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #2643 — THE SAFETY VALVE WAS FITTED AND THE PIPE WENT ROUND IT.
//
// `FollowBlock` exists so that a followed actor can stop a follower receiving their Intents (#2190,
// TRC-FOLLOW-001 §4). `GetFollowedActorsAsync` used to return the RAW follow set, leaving each projection to
// remember to subtract the blockers. Three projections read it; ONE remembered. So a person a practitioner
// had blocked still saw that practitioner's classes in «Актуальне» and «Улюблені» — the block was stored, the
// UI accepted it, one feed honoured it, and it did not work.
//
// The fix subtracts the block inside the repository, so the unfiltered answer is not available to be
// forgotten. This test is against a REAL Postgres because the fix IS the SQL: an anti-join that an in-memory
// fake would happily pretend to run.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class FollowBlockSuppressesFollowedActorsTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_follow_block_suppression_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<RelationshipsDbContext> Options() =>
        new DbContextOptionsBuilder<RelationshipsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task AFollowedActorWhoBlockedMe_IsNotInMyFollowedSet()
    {
        await using (var ctx = new RelationshipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var me = new PlatformActorId(Guid.NewGuid());
        var blockedMe = new PlatformActorId(Guid.NewGuid());   // I follow them; they blocked me
        var didNot = new PlatformActorId(Guid.NewGuid());      // I follow them; they did not

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            ctx.FollowEdges.Add(FollowEdge.Open(me, blockedMe));
            ctx.FollowEdges.Add(FollowEdge.Open(me, didNot));
            ctx.FollowBlocks.Add(FollowBlock.Open(blockedMe, me));
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            var followed = await new EfEdgeRepository(ctx).GetFollowedActorsAsync(me, CancellationToken.None);

            Assert.DoesNotContain(blockedMe, followed);   // the whole point
            Assert.Contains(didNot, followed);            // and only them — not everyone
        }
    }

    // The block is DIRECTED and owned by the blocker (`FollowBlock.Open(blocker, blocked)`). If I block
    // someone I follow, that is my own business and it must not delete them from my feed: I blocked them from
    // seeing ME. Getting this backwards would silently empty a person's feed of the people they chose to see.
    [Fact]
    public async Task SomeoneIBlocked_IsStillInMyFollowedSet_BecauseTheBlockRunsTheOtherWay()
    {
        await using (var ctx = new RelationshipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var me = new PlatformActorId(Guid.NewGuid());
        var iBlockedThem = new PlatformActorId(Guid.NewGuid());

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            ctx.FollowEdges.Add(FollowEdge.Open(me, iBlockedThem));
            ctx.FollowBlocks.Add(FollowBlock.Open(me, iBlockedThem));   // I am the BLOCKER
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            var followed = await new EfEdgeRepository(ctx).GetFollowedActorsAsync(me, CancellationToken.None);

            Assert.Contains(iBlockedThem, followed);
        }
    }

    // A block between two people I have nothing to do with must not touch my feed at all.
    [Fact]
    public async Task ABlockBetweenOtherPeople_DoesNotTouchMyFollowedSet()
    {
        await using (var ctx = new RelationshipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var me = new PlatformActorId(Guid.NewGuid());
        var teacher = new PlatformActorId(Guid.NewGuid());
        var stranger = new PlatformActorId(Guid.NewGuid());

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            ctx.FollowEdges.Add(FollowEdge.Open(me, teacher));
            ctx.FollowBlocks.Add(FollowBlock.Open(teacher, stranger));  // teacher blocked someone else
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            var followed = await new EfEdgeRepository(ctx).GetFollowedActorsAsync(me, CancellationToken.None);

            Assert.Contains(teacher, followed);
        }
    }
}

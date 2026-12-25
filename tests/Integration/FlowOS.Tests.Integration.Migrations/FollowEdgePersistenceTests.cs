using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #2187 (TRC-FOLLOW-001): FollowEdge must survive the EF round-trip and its platform-scoped
// (cross-tenant) actor-id predicates must translate. Exercised through the DbContext directly,
// mirroring the repository's LINQ (EfEdgeRepository is internal to the Infrastructure assembly).
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class FollowEdgePersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_follow_edge_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<RelationshipsDbContext> Options() =>
        new DbContextOptionsBuilder<RelationshipsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task FollowEdge_RoundTripsAndResolvesFollowedActors()
    {
        await using (var ctx = new RelationshipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var follower = new PlatformActorId(Guid.NewGuid());
        var followedA = new PlatformActorId(Guid.NewGuid());
        var followedB = new PlatformActorId(Guid.NewGuid());

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            ctx.FollowEdges.Add(FollowEdge.Open(follower, followedA));
            ctx.FollowEdges.Add(FollowEdge.Open(follower, followedB));
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            var followed = await ctx.FollowEdges
                .Where(e => e.FollowerId == follower)
                .Select(e => new PlatformActorId(e.FollowedId))
                .ToListAsync();
            Assert.Equal(2, followed.Count);
            Assert.Contains(followedA, followed);
            Assert.Contains(followedB, followed);

            // Directed: the reverse pair must not resolve as a follow.
            Assert.True(await ctx.FollowEdges.AnyAsync(e => e.FollowerId == follower && e.FollowedId == followedA.Value));
            Assert.False(await ctx.FollowEdges.AnyAsync(e => e.FollowerId == followedA && e.FollowedId == follower.Value));

            var edge = await ctx.FollowEdges.FirstOrDefaultAsync(e => e.FollowerId == follower && e.FollowedId == followedA.Value);
            Assert.NotNull(edge);
            Assert.Equal(follower, edge!.FollowerId);
            Assert.Equal(FollowedRef.ForActor(followedA), edge.Followed);
        }
    }

    [Fact]
    public async Task DuplicateFollowPair_ViolatesUniqueIndex()
    {
        await using (var ctx = new RelationshipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var follower = new PlatformActorId(Guid.NewGuid());
        var followed = new PlatformActorId(Guid.NewGuid());

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            ctx.FollowEdges.Add(FollowEdge.Open(follower, followed));
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            ctx.FollowEdges.Add(FollowEdge.Open(follower, followed));
            await Assert.ThrowsAnyAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
        }
    }
}

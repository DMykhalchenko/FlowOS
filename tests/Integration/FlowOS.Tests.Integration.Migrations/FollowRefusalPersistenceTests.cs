// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// DEC-457 (#14021): what a person stopped following is kept, one row per pair, and read back.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class FollowRefusalPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_follow_refusal_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<RelationshipsDbContext> Options() =>
        new DbContextOptionsBuilder<RelationshipsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task FollowRefusal_RoundTripsOnePerPair()
    {
        await using (var ctx = new RelationshipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var follower = new PlatformActorId(Guid.NewGuid());
        var teacher = new PlatformActorId(Guid.NewGuid());
        var refusedAt = new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            ctx.FollowRefusals.Add(new FollowRefusal(follower, teacher, refusedAt));
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            var kept = await ctx.FollowRefusals.SingleAsync(e => e.FollowerId == follower && e.FollowedId == teacher);
            Assert.Equal(refusedAt, kept.RefusedAt);
            Assert.False(await ctx.FollowRefusals.AnyAsync(e => e.FollowerId == teacher));

            ctx.ChangeTracker.Clear();
            ctx.FollowRefusals.Add(new FollowRefusal(follower, teacher, refusedAt));
            var twice = await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)twice.InnerException!).SqlState);
        }
    }
}

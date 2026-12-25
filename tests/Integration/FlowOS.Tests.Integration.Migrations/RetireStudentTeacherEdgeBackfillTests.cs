using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #2191 (TRC-FOLLOW-001): the RetireStudentTeacherEdge migration backfills every existing
// student→teacher follow into FollowEdge before dropping student_teacher_edges, and must not duplicate
// a pair the generalized profile-page follow toggle already created (ON CONFLICT DO NOTHING).
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class RetireStudentTeacherEdgeBackfillTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    // The migration immediately preceding RetireStudentTeacherEdge — student_teacher_edges still exists
    // at this point, so we can seed it before applying the retire+backfill migration.
    private const string BeforeRetireMigration = "20260708095740_AddFollowBlock";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_retire_ste_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<RelationshipsDbContext> Options() =>
        new DbContextOptionsBuilder<RelationshipsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task RetireMigration_BackfillsStudentTeacherEdgesIntoFollowEdges_WithoutDuplicating()
    {
        var student = Guid.NewGuid();
        var teacherA = Guid.NewGuid();
        var teacherB = Guid.NewGuid();

        // Migrate up to just before the retire migration so student_teacher_edges still exists.
        await using (var ctx = new RelationshipsDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BeforeRetireMigration);

        // Two student→teacher follows to backfill; plus a colliding follow_edge for teacherB (as if the
        // profile-page toggle already created it) to exercise ON CONFLICT DO NOTHING.
        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            await ctx.Database.ExecuteSqlRawAsync(
                "INSERT INTO relationships.student_teacher_edges (id, student_actor_id, teacher_actor_id, established_at) VALUES ({0}, {1}, {2}, now())",
                Guid.NewGuid(), student, teacherA);
            await ctx.Database.ExecuteSqlRawAsync(
                "INSERT INTO relationships.student_teacher_edges (id, student_actor_id, teacher_actor_id, established_at) VALUES ({0}, {1}, {2}, now())",
                Guid.NewGuid(), student, teacherB);
            await ctx.Database.ExecuteSqlRawAsync(
                "INSERT INTO relationships.follow_edges (id, follower_actor_id, followed_actor_id, established_at) VALUES ({0}, {1}, {2}, now())",
                Guid.NewGuid(), student, teacherB);
        }

        // Apply the retire migration → backfill runs, then the table is dropped.
        await using (var ctx = new RelationshipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using (var verify = new RelationshipsDbContext(Options()))
        {
            var followed = await verify.FollowEdges
                .Where(e => e.FollowerId == new PlatformActorId(student))
                .Select(e => e.FollowedId)
                .ToListAsync();

            Assert.Contains(teacherA, followed);              // backfilled from student_teacher_edges
            Assert.Contains(teacherB, followed);              // already present via the toggle
            Assert.Equal(2, followed.Count);                  // ON CONFLICT: teacherB not duplicated

            // The retired table is gone.
            var tableExists = await verify.Database
                .SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = 'relationships' AND table_name = 'student_teacher_edges') AS \"Value\"")
                .SingleAsync();
            Assert.False(tableExists);
        }
    }
}

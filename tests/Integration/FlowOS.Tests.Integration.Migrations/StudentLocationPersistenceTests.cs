using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #1753: a student's self-declared Location must survive the EF round-trip.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class StudentLocationPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_student_location_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<RelationshipsDbContext> Options() =>
        new DbContextOptionsBuilder<RelationshipsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task Location_RoundTripsThroughEf()
    {
        await using (var ctx = new RelationshipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var actorId = new PlatformActorId(Guid.NewGuid());

        var before = DateTimeOffset.UtcNow;
        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            var profile = StudentProfile.Provision(actorId, "Ivan Petrenko");
            profile.SetLocation(new Location("Odesa"));
            ctx.StudentProfiles.Add(profile);
            await ctx.SaveChangesAsync();
        }
        var after = DateTimeOffset.UtcNow;

        await using (var ctx = new RelationshipsDbContext(Options()))
        {
            var reloaded = await ctx.StudentProfiles.FirstAsync(p => p.ActorId == actorId);
            Assert.Equal("Odesa", reloaded.Location!.Value.City);
            // CreatedAtUtc set at Provision survives the EF round-trip (drives the student hero practice-time).
            Assert.InRange(reloaded.CreatedAtUtc, before, after);
        }
    }
}

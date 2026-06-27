using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #1753: a student's self-declared Location must survive the EF round-trip.
[Trait("Category", "RequiresContainer")]
public sealed class StudentLocationPersistenceTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("flowos_student_location_test")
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

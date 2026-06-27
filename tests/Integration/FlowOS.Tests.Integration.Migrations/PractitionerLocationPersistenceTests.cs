using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #1753: Location and the persisted CreatedAtUtc must survive the EF round-trip into the read DTO.
[Trait("Category", "RequiresContainer")]
public sealed class PractitionerLocationPersistenceTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("flowos_practitioner_location_test")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();
    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    private DbContextOptions<PractitionerDbContext> Options() =>
        new DbContextOptionsBuilder<PractitionerDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

    [Fact]
    public async Task LocationAndCreatedAt_RoundTripIntoDto()
    {
        await using (var ctx = new PractitionerDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var actorId = new PlatformActorId(Guid.NewGuid());

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            var profile = PractitionerProfile.Create(actorId, "Daria Koval");
            profile.SetDisciplines([new PractitionerDiscipline("Hatha", "Earth", DisciplineElement.Earth)]);
            profile.SetLocation(new Location("Kyiv"));
            ctx.PractitionerProfiles.Add(profile);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            var reloaded = await ctx.PractitionerProfiles.FirstAsync(p => p.ActorId == actorId);
            Assert.Equal("Kyiv", reloaded.Location!.Value.City);
            Assert.NotEqual(default, reloaded.CreatedAtUtc);

            var dto = PractitionerProfileDto.From(reloaded);
            Assert.Equal("Kyiv", dto.Location);
            Assert.Equal(reloaded.CreatedAtUtc, dto.CreatedAtUtc);
        }
    }
}

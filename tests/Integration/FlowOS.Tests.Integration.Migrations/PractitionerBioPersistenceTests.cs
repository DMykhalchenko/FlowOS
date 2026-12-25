using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #2773: the bio value object must survive the EF round-trip (AddPractitionerBio migration + the
// nullable-string value conversion), into both the own and public read DTOs; and clearing it must
// persist as NULL, never an empty string.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class PractitionerBioPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_practitioner_bio_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PractitionerDbContext> Options() =>
        new DbContextOptionsBuilder<PractitionerDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task Bio_RoundTripsIntoDtos_AndClearsToNull()
    {
        await using (var ctx = new PractitionerDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var actorId = new PlatformActorId(Guid.NewGuid());

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            var profile = PractitionerProfile.Create(actorId, "Daria Koval");
            profile.SetDisciplines([new PractitionerDiscipline("Hatha", "Earth", DisciplineElement.Earth)]);
            profile.SetBio(new PractitionerBio("Ten years of Hatha, mornings by the river."));
            ctx.PractitionerProfiles.Add(profile);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            var reloaded = await ctx.PractitionerProfiles.FirstAsync(p => p.ActorId == actorId);
            Assert.Equal("Ten years of Hatha, mornings by the river.", reloaded.Bio!.Value.Text);

            Assert.Equal(reloaded.Bio.Value.Text, PractitionerProfileDto.From(reloaded).Bio);
            Assert.Equal(reloaded.Bio.Value.Text, PublicPractitionerProfileDto.From(reloaded).Bio);

            reloaded.ClearBio();
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            var reloaded = await ctx.PractitionerProfiles.FirstAsync(p => p.ActorId == actorId);
            Assert.Null(reloaded.Bio);
            Assert.Null(PractitionerProfileDto.From(reloaded).Bio);
        }
    }
}

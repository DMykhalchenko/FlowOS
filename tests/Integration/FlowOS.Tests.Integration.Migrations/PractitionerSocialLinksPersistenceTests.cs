// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #5514: the social links must survive the EF round-trip (AddPractitionerSocialLinks migration + the
// jsonb value conversion) into both read DTOs, keep their canon order, and clear back to an empty
// collection rather than to a row the page would try to render.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class PractitionerSocialLinksPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"flowos_practitioner_social_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<PractitionerDbContext> Options() =>
        new DbContextOptionsBuilder<PractitionerDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task SocialLinks_RoundTripIntoDtos_InCanonOrder_AndClearToEmpty()
    {
        await using (var ctx = new PractitionerDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var actorId = new PlatformActorId(Guid.NewGuid());

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            var profile = PractitionerProfile.Create(actorId, "Daria Koval");
            profile.SetDisciplines([new PractitionerDiscipline("Hatha", "Earth", DisciplineElement.Earth)]);

            // Written OUT of canon order on purpose — the order the page renders must come from the
            // aggregate, not from the order somebody happened to fill the form in.
            profile.SetSocialLink(SocialLink.Create(SocialNetwork.Website, "https://daria.example"));
            profile.SetSocialLink(SocialLink.Create(SocialNetwork.Telegram, "@daria"));
            profile.SetSocialLink(SocialLink.Create(SocialNetwork.Instagram, "https://www.instagram.com/daria/"));

            ctx.PractitionerProfiles.Add(profile);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            var reloaded = await ctx.PractitionerProfiles.FirstAsync(p => p.ActorId == actorId);

            Assert.Equal(
                [SocialNetwork.Instagram, SocialNetwork.Telegram, SocialNetwork.Website],
                reloaded.SocialLinks.Select(l => l.Network));

            // The URL form the handle/URL normalization produced is what came back — not the `www.` +
            // trailing-slash string that went in.
            Assert.Equal("https://instagram.com/daria", reloaded.SocialLinks.First().Url);

            var publicDto = PublicPractitionerProfileDto.From(reloaded);
            Assert.Equal(
                ["Instagram", "Telegram", "Website"],
                publicDto.SocialLinks!.Select(l => l.Network));
            Assert.Equal("https://t.me/daria", publicDto.SocialLinks![1].Url);

            var ownDto = PractitionerProfileDto.From(reloaded);
            Assert.Equal(3, ownDto.SocialLinks!.Count);

            reloaded.ClearSocialLink(SocialNetwork.Telegram);
            reloaded.ClearSocialLink(SocialNetwork.Website);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            var reloaded = await ctx.PractitionerProfiles.FirstAsync(p => p.ActorId == actorId);

            var remaining = Assert.Single(reloaded.SocialLinks);
            Assert.Equal(SocialNetwork.Instagram, remaining.Network);
            Assert.Single(PublicPractitionerProfileDto.From(reloaded).SocialLinks!);
        }
    }

    // A profile written before this column existed backfills to '[]'::jsonb, and a profile whose links
    // are all cleared reaches the same state — both must read as "no region", never as a failed load.
    [Fact]
    public async Task ProfileWithNoSocialLinks_ReadsAsAnEmptyCollection()
    {
        await using (var ctx = new PractitionerDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var actorId = new PlatformActorId(Guid.NewGuid());

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            var profile = PractitionerProfile.Create(actorId, "Oleh Kravets");
            profile.SetDisciplines([new PractitionerDiscipline("Ashtanga", "Fire", DisciplineElement.Fire)]);
            ctx.PractitionerProfiles.Add(profile);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            var reloaded = await ctx.PractitionerProfiles.FirstAsync(p => p.ActorId == actorId);
            Assert.Empty(reloaded.SocialLinks);
            Assert.Empty(PublicPractitionerProfileDto.From(reloaded).SocialLinks!);
        }
    }
}

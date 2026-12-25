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

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_practitioner_social_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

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

    // #5514, found in review (QA): DeserializeSocialLinks DROPS a row whose network name is unknown or
    // whose URL no longer parses, rather than throwing — the deliberate choice, because this is
    // decorative unverified data on an aggregate that also carries the practitioner's identity, and one
    // bad link must not make the profile unloadable. Until this test that branch had only a comment.
    //
    // Written as RAW SQL on purpose: the domain cannot produce these rows — that is the whole point of
    // the value object — so the only honest way to exercise the branch is to put a row in the database
    // that a future migration, a hand edit, or a renamed enum member could put there.
    //
    // Two good rows bracket the four bad ones, and they are the control: "the bad rows were dropped" and
    // "the whole column failed to parse and came back empty" are the same observation without them.
    [Fact]
    public async Task MalformedRows_AreDropped_WhileTheGoodOnesInTheSameColumnSurvive()
    {
        await using (var ctx = new PractitionerDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var actorId = new PlatformActorId(Guid.NewGuid());

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            var profile = PractitionerProfile.Create(actorId, "Daria Koval");
            profile.SetDisciplines([new PractitionerDiscipline("Hatha", "Earth", DisciplineElement.Earth)]);
            ctx.PractitionerProfiles.Add(profile);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            // The JSON travels as a PARAMETER, not inline: ExecuteSqlRawAsync runs its sql through
            // string.Format, so every `{` in a literal document is read as a placeholder and the call
            // throws FormatException before Postgres ever sees it.
            const string MalformedJson = """
                [
                  {"Network":"Instagram","Url":"https://instagram.com/daria"},
                  {"Network":"MySpace","Url":"https://myspace.com/daria"},
                  {"Network":"Telegram","Url":"not a url at all"},
                  {"Network":"Telegram","Url":""},
                  {"Network":"","Url":"https://t.me/daria"},
                  {"Network":"Website","Url":"https://daria.example"}
                ]
                """;

            await ctx.Database.ExecuteSqlRawAsync(
                "update practitioner.practitioner_profiles set social_links = CAST({0} AS jsonb) where actor_id = {1}",
                MalformedJson,
                actorId.Value);
        }

        await using (var ctx = new PractitionerDbContext(Options()))
        {
            var reloaded = await ctx.PractitionerProfiles.FirstAsync(p => p.ActorId == actorId);

            // The profile LOADED — the assertion the drop-rather-than-throw choice exists for.
            Assert.Equal("Daria Koval", reloaded.DisplayName);

            Assert.Equal(
                [SocialNetwork.Instagram, SocialNetwork.Website],
                reloaded.SocialLinks.Select(l => l.Network));
            Assert.Equal("https://instagram.com/daria", reloaded.SocialLinks.First().Url);

            // And the page sees the same two, not a region that silently vanished.
            Assert.Equal(2, PublicPractitionerProfileDto.From(reloaded).SocialLinks!.Count);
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

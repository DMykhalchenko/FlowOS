using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// #3888 — the catalog's location filter resolves to a profile-id allow-list before this handler ever
// runs (see DiscoverClient); these tests cover the allow-list intersection itself, at the query layer.
public sealed class SearchPractitionersHandlerTests
{
    private static async Task<PractitionerProfileId> CreateActiveProfileAsync(
        FakePractitionerProfileRepository repo, string displayName)
    {
        var profile = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(PlatformActorId.New(), displayName), CancellationToken.None);
        var profileId = PractitionerProfileId.From(profile.Id);

        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(profileId, "Hatha Yoga", "Yoga"), CancellationToken.None);

        await new ActivatePractitionerProfileHandler(repo)
            .HandleAsync(new ActivatePractitionerProfileCommand(profileId), CancellationToken.None);

        return profileId;
    }

    // #9108 — the catalog card's cover photo is the one the /p hero shows: the FIRST photo of the gallery (D52-P7: the order is
    // the cover), else none (the cover is then the discipline aura).
    [Fact]
    public async Task MainPhotoRef_IsTheFirstGalleryPhoto_ElseNull()
    {
        var repo = new FakePractitionerProfileRepository();
        var none = await CreateActiveProfileAsync(repo, "None");
        var first = await CreateActiveProfileAsync(repo, "First");
        var reordered = await CreateActiveProfileAsync(repo, "Reordered");

        var withFirst = (await repo.FindAsync(first, CancellationToken.None))!;
        withFirst.AddGalleryItem(MediaRef.From("a.1"));
        withFirst.AddGalleryItem(MediaRef.From("a.2"));
        var withReordered = (await repo.FindAsync(reordered, CancellationToken.None))!;
        withReordered.AddGalleryItem(MediaRef.From("b.1"));
        withReordered.AddGalleryItem(MediaRef.From("b.2"));
        withReordered.ReorderGallery([MediaRef.From("b.2"), MediaRef.From("b.1")]);

        var results = await new SearchPractitionersHandler(repo)
            .HandleAsync(new SearchPractitionersQuery(null, null), CancellationToken.None);

        Assert.Null(results.Single(r => r.DisplayName == "None").MainPhotoRef);
        Assert.Equal("a.1", results.Single(r => r.DisplayName == "First").MainPhotoRef);
        Assert.Equal("b.2", results.Single(r => r.DisplayName == "Reordered").MainPhotoRef);
    }

    // D49-D7 (#9311) — an own discipline is on /p only: the directory row never lists it.
    [Fact]
    public async Task TheDirectoryRow_NeverListsAnOwnDiscipline()
    {
        var repo = new FakePractitionerProfileRepository();
        var id = await CreateActiveProfileAsync(repo, "Olena");
        (await repo.FindAsync(id, CancellationToken.None))!.AddOwnDiscipline("Акройога для пар", "movement-body");

        var results = await new SearchPractitionersHandler(repo)
            .HandleAsync(new SearchPractitionersQuery(null, null), CancellationToken.None);

        Assert.Equal(["Hatha Yoga"], results.Single().Disciplines.Select(d => d.Name));
    }

    // D49-D3 (#7668) — the ★ disciplines come first on the directory card, the rest keep their order.
    [Fact]
    public async Task TheDirectoryRow_ListsTheStarredDisciplinesFirst()
    {
        var repo = new FakePractitionerProfileRepository();
        var id = await CreateActiveProfileAsync(repo, "Olena");
        var profile = (await repo.FindAsync(id, CancellationToken.None))!;
        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(id, "Pilates", "Pilates"), CancellationToken.None);
        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(id, "Mobility", "Mobility"), CancellationToken.None);
        profile.SetDisciplineDetail("Mobility", isMain: true, sinceYear: null, credential: null, DateTimeOffset.UnixEpoch);

        var results = await new SearchPractitionersHandler(repo)
            .HandleAsync(new SearchPractitionersQuery(null, null), CancellationToken.None);

        Assert.Equal(["Mobility", "Hatha Yoga", "Pilates"], results.Single().Disciplines.Select(d => d.Name));
    }

    // #6675 — the directory's name search: a case-insensitive substring of the display name, trimmed.
    [Theory]
    [InlineData("olena")]
    [InlineData("  LENA ")]
    public async Task NameContains_NarrowsResultsToMatchingDisplayNames_IgnoringCaseAndPadding(string typed)
    {
        var repo = new FakePractitionerProfileRepository();
        await CreateActiveProfileAsync(repo, "Olena Kravets");
        await CreateActiveProfileAsync(repo, "Andriy Bondar");

        var results = await new SearchPractitionersHandler(repo)
            .HandleAsync(new SearchPractitionersQuery(null, null, NameContains: typed), CancellationToken.None);

        Assert.Equal("Olena Kravets", Assert.Single(results).DisplayName);
    }

    [Fact]
    public async Task NameContains_NoMatch_ReturnsNothing_AndBlankAppliesNoFilter()
    {
        var repo = new FakePractitionerProfileRepository();
        await CreateActiveProfileAsync(repo, "Olena Kravets");
        var handler = new SearchPractitionersHandler(repo);

        Assert.Empty(await handler.HandleAsync(
            new SearchPractitionersQuery(null, null, NameContains: "zzz"), CancellationToken.None));
        Assert.Single(await handler.HandleAsync(
            new SearchPractitionersQuery(null, null, NameContains: "   "), CancellationToken.None));
    }

    [Fact]
    public async Task ProfileIdAllowList_NarrowsResultsToTheGivenProfiles()
    {
        var repo = new FakePractitionerProfileRepository();
        var kept = await CreateActiveProfileAsync(repo, "Kept");
        await CreateActiveProfileAsync(repo, "Excluded");

        var handler = new SearchPractitionersHandler(repo);
        var query = new SearchPractitionersQuery(null, null, ProfileIdAllowList: [kept]);

        var results = await handler.HandleAsync(query, CancellationToken.None);

        var result = Assert.Single(results);
        Assert.Equal("Kept", result.DisplayName);
    }

    // The caller is expected to short-circuit before calling when it already knows the allow-list is
    // empty (a locality with no listable tenants — see DiscoverClient), but the query layer must still
    // treat an empty (non-null) list as "match nothing", not "no filter", if it is ever called this way.
    [Fact]
    public async Task ProfileIdAllowList_Empty_MatchesNoProfiles()
    {
        var repo = new FakePractitionerProfileRepository();
        await CreateActiveProfileAsync(repo, "Anyone");

        var handler = new SearchPractitionersHandler(repo);
        var query = new SearchPractitionersQuery(null, null, ProfileIdAllowList: []);

        var results = await handler.HandleAsync(query, CancellationToken.None);

        Assert.Empty(results);
    }

    [Fact]
    public async Task ProfileIdAllowList_Null_AppliesNoLocationFilter()
    {
        var repo = new FakePractitionerProfileRepository();
        await CreateActiveProfileAsync(repo, "A");
        await CreateActiveProfileAsync(repo, "B");

        var handler = new SearchPractitionersHandler(repo);
        var query = new SearchPractitionersQuery(null, null);

        var results = await handler.HandleAsync(query, CancellationToken.None);

        Assert.Equal(2, results.Count);
    }

    // #5806 — PractitionerProfile.Create refuses an email-shaped name outright (#5737), so a row this
    // shaped can only exist in production from before that guard shipped. Simulated here the same way
    // StudioCollaborationTests fakes a pre-migration aggregate state: build a valid profile, then
    // reflectively overwrite the field EF materialization would set directly from a legacy row.
    private static void ForceLegacyDisplayName(PractitionerProfile profile, string legacyDisplayName)
        => typeof(PractitionerProfile)
            .GetProperty(nameof(PractitionerProfile.DisplayName))!
            .SetValue(profile, legacyDisplayName);

    [Fact]
    public async Task Search_ProfileWithLegacyEmailShapedDisplayName_ReturnsOnlyTheLocalPart()
    {
        var repo = new FakePractitionerProfileRepository();
        var profileId = await CreateActiveProfileAsync(repo, "Placeholder");
        var profile = await repo.FindAsync(profileId, CancellationToken.None);
        ForceLegacyDisplayName(profile!, "stand.student@demo.flowos.ua");

        var handler = new SearchPractitionersHandler(repo);
        var results = await handler.HandleAsync(new SearchPractitionersQuery(null, null), CancellationToken.None);

        var result = Assert.Single(results);
        Assert.Equal("stand.student", result.DisplayName);
    }
}

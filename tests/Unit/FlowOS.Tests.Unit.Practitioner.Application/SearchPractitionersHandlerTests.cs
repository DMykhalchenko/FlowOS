using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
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
}

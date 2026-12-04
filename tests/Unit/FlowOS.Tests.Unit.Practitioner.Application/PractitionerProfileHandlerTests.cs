using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

public sealed class PractitionerProfileHandlerTests
{
    private static readonly OperatorContext Operator = new OperatorContext(PlatformActorId.From(Guid.Parse("0a0a0a0a-0000-4000-8000-00000000c0de")));

    private static readonly PlatformActorId Actor = PlatformActorId.New();

    [Fact]
    public async Task CreatePractitionerProfile_ReturnsDto_AndPersists()
    {
        var repo = new FakePractitionerProfileRepository();
        var handler = new CreatePractitionerProfileHandler(repo);

        var dto = await handler.HandleAsync(
            new CreatePractitionerProfileCommand(Actor, "Olena Kovalenko"),
            CancellationToken.None);

        Assert.Equal("Olena Kovalenko", dto.DisplayName);
        Assert.Equal("Draft", dto.Status);
        Assert.True(repo.SaveChangesCalled);
    }

    // #2818 — the owner-declared practice-start year round-trips through the DTO, and a null clears it.
    [Fact]
    public async Task SetPracticeSince_SetsTheYear_ThenNullClearsIt()
    {
        var repo = new FakePractitionerProfileRepository();
        await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena Kovalenko"), CancellationToken.None);
        var handler = new SetPractitionerPracticeSinceHandler(repo);

        var set = await handler.HandleAsync(new SetPractitionerPracticeSinceCommand(Actor, 2015), CancellationToken.None);
        Assert.Equal(2015, set.PracticeSinceYear);

        var cleared = await handler.HandleAsync(new SetPractitionerPracticeSinceCommand(Actor, null), CancellationToken.None);
        Assert.Null(cleared.PracticeSinceYear);
    }

    [Fact]
    public async Task ActivatePractitionerProfile_WithDiscipline_ReturnsActive()
    {
        var repo = new FakePractitionerProfileRepository();
        var profileDto = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);

        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(
                PractitionerProfileId.From(profileDto.Id), "Hatha Yoga", "Yoga"),
                CancellationToken.None);

        var result = await new ActivatePractitionerProfileHandler(repo)
            .HandleAsync(new ActivatePractitionerProfileCommand(
                PractitionerProfileId.From(profileDto.Id)),
                CancellationToken.None);

        Assert.Equal("Active", result.Status);
    }

    [Fact]
    public async Task ActivatePractitionerProfile_ProfileNotFound_Throws()
    {
        var repo = new FakePractitionerProfileRepository();
        var handler = new ActivatePractitionerProfileHandler(repo);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new ActivatePractitionerProfileCommand(PractitionerProfileId.New()),
                CancellationToken.None));

        Assert.Equal("practitioner.profile_not_found", ex.Message);
    }

    [Fact]
    public async Task AddDiscipline_AppendsToProfile()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);

        var result = await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(
                PractitionerProfileId.From(created.Id), "Vinyasa", "Yoga"),
                CancellationToken.None);

        Assert.Contains(result.Disciplines, d => d.Name == "Vinyasa");
    }

    [Fact]
    public async Task RemoveDiscipline_RemovesFromProfile()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);
        var id = PractitionerProfileId.From(created.Id);
        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(id, "Hatha Yoga", "Yoga"), CancellationToken.None);

        var result = await new RemoveDisciplineHandler(repo)
            .HandleAsync(new RemoveDisciplineCommand(id, "Hatha Yoga"), CancellationToken.None);

        Assert.DoesNotContain(result.Disciplines, d => d.Name == "Hatha Yoga");
    }

    [Fact]
    public async Task GetPractitionerProfile_ReturnsNull_ForUnknownId()
    {
        var repo = new FakePractitionerProfileRepository();
        var handler = new GetPractitionerProfileHandler(repo);

        var result = await handler.HandleAsync(
            new GetPractitionerProfileQuery(PractitionerProfileId.New()),
            CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetPractitionersByDiscipline_ReturnsMatchingProfiles()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);
        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(
                PractitionerProfileId.From(created.Id), "Hatha Yoga", "Yoga"),
                CancellationToken.None);

        var results = await new GetPractitionersByDisciplineHandler(repo)
            .HandleAsync(new GetPractitionersByDisciplineQuery("Hatha Yoga"), CancellationToken.None);

        Assert.Single(results);
    }

    // #3966 — Discover's undeclared-teacher fallback resolves a profile by actor id alone, with no
    // discipline gate in front of it to make "you must have declared this" an implicit Active check.
    // GetByActorIdsAsync has to enforce Active itself, or a Draft/Suspended/Deleted profile could surface
    // in a public feed the moment its actor teaches a matching-discipline slot.
    [Fact]
    public async Task GetPractitionersByActorIds_ExcludesNonActiveProfiles()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Демо Викладач"), CancellationToken.None);
        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(
                PractitionerProfileId.From(created.Id), "Vinyasa", "Yoga"),
                CancellationToken.None);
        // Deliberately left in Draft — never Activated.

        var results = await new GetPractitionersByActorIdsHandler(repo, new AllVisibleHiddenActors())
            .HandleAsync(new GetPractitionersByActorIdsQuery([Actor]), CancellationToken.None);

        Assert.Empty(results);
    }

    [Fact]
    public async Task GetPractitionersByActorIds_ReturnsActiveMatchingProfile()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Демо Викладач"), CancellationToken.None);
        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(
                PractitionerProfileId.From(created.Id), "Vinyasa", "Yoga"),
                CancellationToken.None);
        await new ActivatePractitionerProfileHandler(repo)
            .HandleAsync(new ActivatePractitionerProfileCommand(PractitionerProfileId.From(created.Id)), CancellationToken.None);

        var results = await new GetPractitionersByActorIdsHandler(repo, new AllVisibleHiddenActors())
            .HandleAsync(new GetPractitionersByActorIdsQuery([Actor]), CancellationToken.None);

        Assert.Single(results);
    }

    [Fact]
    public async Task CreatePractitionerProfile_EmptyDisplayName_Throws()
    {
        var repo = new FakePractitionerProfileRepository();
        var handler = new CreatePractitionerProfileHandler(repo);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new CreatePractitionerProfileCommand(Actor, ""), CancellationToken.None));

        Assert.Equal("practitioner.display_name_required", ex.Message);
    }

    [Fact]
    public async Task ActivatePractitionerProfile_NoDisciplines_Throws()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ActivatePractitionerProfileHandler(repo)
                .HandleAsync(new ActivatePractitionerProfileCommand(
                    PractitionerProfileId.From(created.Id)), CancellationToken.None));

        Assert.Equal("practitioner.at_least_one_discipline_required", ex.Message);
    }

    [Fact]
    public async Task ActivatePractitionerProfile_AlreadyActive_Throws()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);
        var id = PractitionerProfileId.From(created.Id);
        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(id, "Hatha Yoga", "Yoga"), CancellationToken.None);
        await new ActivatePractitionerProfileHandler(repo)
            .HandleAsync(new ActivatePractitionerProfileCommand(id), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ActivatePractitionerProfileHandler(repo)
                .HandleAsync(new ActivatePractitionerProfileCommand(id), CancellationToken.None));

        Assert.Equal("practitioner.profile_not_in_draft", ex.Message);
    }

    [Fact]
    public async Task SuspendPractitionerProfile_ActiveProfile_ReturnsSuspended()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);
        var id = PractitionerProfileId.From(created.Id);
        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(id, "Hatha Yoga", "Yoga"), CancellationToken.None);
        await new ActivatePractitionerProfileHandler(repo)
            .HandleAsync(new ActivatePractitionerProfileCommand(id), CancellationToken.None);

        var result = await new SuspendPractitionerProfileHandler(repo)
            .HandleAsync(new SuspendPractitionerProfileCommand(id, "policy.violation", Operator), CancellationToken.None);

        Assert.Equal("Suspended", result.Status);
    }

    [Fact]
    public async Task SuspendPractitionerProfile_EmptyReasonCode_Throws()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);
        var id = PractitionerProfileId.From(created.Id);
        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(id, "Hatha Yoga", "Yoga"), CancellationToken.None);
        await new ActivatePractitionerProfileHandler(repo)
            .HandleAsync(new ActivatePractitionerProfileCommand(id), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SuspendPractitionerProfileHandler(repo)
                .HandleAsync(new SuspendPractitionerProfileCommand(id, "", Operator), CancellationToken.None));

        Assert.Equal("practitioner.reason_code_required", ex.Message);
    }

    [Fact]
    public async Task SuspendPractitionerProfile_AlreadySuspended_Throws()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);
        var id = PractitionerProfileId.From(created.Id);
        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(id, "Hatha Yoga", "Yoga"), CancellationToken.None);
        await new ActivatePractitionerProfileHandler(repo)
            .HandleAsync(new ActivatePractitionerProfileCommand(id), CancellationToken.None);
        await new SuspendPractitionerProfileHandler(repo)
            .HandleAsync(new SuspendPractitionerProfileCommand(id, "policy.violation", Operator), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SuspendPractitionerProfileHandler(repo)
                .HandleAsync(new SuspendPractitionerProfileCommand(id, "policy.violation", Operator), CancellationToken.None));

        Assert.Equal("practitioner.profile_cannot_be_suspended", ex.Message);
    }

    // #12075 — the operator's way out of a suspension: the handler loads, reinstates and saves; the profile is back in Draft.
    [Fact]
    public async Task ReinstatePractitionerProfile_SuspendedProfile_ReturnsDraft()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);
        var id = PractitionerProfileId.From(created.Id);
        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(id, "Hatha Yoga", "Yoga"), CancellationToken.None);
        await new ActivatePractitionerProfileHandler(repo)
            .HandleAsync(new ActivatePractitionerProfileCommand(id), CancellationToken.None);
        await new SuspendPractitionerProfileHandler(repo)
            .HandleAsync(new SuspendPractitionerProfileCommand(id, "policy.violation", Operator), CancellationToken.None);

        var result = await new ReinstatePractitionerProfileHandler(repo)
            .HandleAsync(new ReinstatePractitionerProfileCommand(id, Operator), CancellationToken.None);

        Assert.Equal("Draft", result.Status);
    }

    [Fact]
    public async Task ReinstatePractitionerProfile_UnknownProfile_ThrowsNotFound()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ReinstatePractitionerProfileHandler(new FakePractitionerProfileRepository())
                .HandleAsync(new ReinstatePractitionerProfileCommand(PractitionerProfileId.From(Guid.NewGuid()), Operator), CancellationToken.None));

        Assert.Equal("practitioner.profile_not_found", ex.Message);
    }

    // #4888 — the catalog (SearchAsync) and the sitemap (ListPublicProfilesAsync) are documented to share
    // one listability predicate (Status == Active, #3726), and Suspend() is the operator's only lever to
    // pull a wrongly-public profile — a platform service account that went through onboarding — out of
    // both. #4859 shipped that lever with no test proving it actually closes both doors; this is that
    // proof, on both surfaces from one Suspend() call.
    [Fact]
    public async Task SuspendPractitionerProfile_RemovesItFromBothCatalogAndSitemapPredicates()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "FlowOS Admin"), CancellationToken.None);
        var id = PractitionerProfileId.From(created.Id);
        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(id, "Hatha Yoga", "Yoga"), CancellationToken.None);
        await new ActivatePractitionerProfileHandler(repo)
            .HandleAsync(new ActivatePractitionerProfileCommand(id), CancellationToken.None);

        Assert.Contains(await repo.ListPublicProfilesAsync(CancellationToken.None), p => p.ActorId == Actor);
        Assert.Contains(
            await repo.SearchAsync(null, null, 0, 20, CancellationToken.None),
            p => p.Id == id);

        await new SuspendPractitionerProfileHandler(repo)
            .HandleAsync(new SuspendPractitionerProfileCommand(id, "platform.service_account", Operator), CancellationToken.None);

        Assert.DoesNotContain(await repo.ListPublicProfilesAsync(CancellationToken.None), p => p.ActorId == Actor);
        Assert.DoesNotContain(
            await repo.SearchAsync(null, null, 0, 20, CancellationToken.None),
            p => p.Id == id);
    }

    [Fact]
    public async Task AddDiscipline_Duplicate_Throws()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);
        var id = PractitionerProfileId.From(created.Id);
        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(id, "Hatha Yoga", "Yoga"), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
                .HandleAsync(new AddDisciplineCommand(id, "Hatha Yoga", "Yoga"), CancellationToken.None));

        Assert.Equal("practitioner.discipline_already_added", ex.Message);
    }

    [Fact]
    public async Task RemoveDiscipline_NotFound_Throws()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);
        var id = PractitionerProfileId.From(created.Id);
        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(id, "Hatha Yoga", "Yoga"), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RemoveDisciplineHandler(repo)
                .HandleAsync(new RemoveDisciplineCommand(id, "Vinyasa"), CancellationToken.None));

        Assert.Equal("practitioner.discipline_not_found", ex.Message);
    }

    [Fact]
    public async Task RemoveDiscipline_LastDisciplineWhileActive_Throws()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);
        var id = PractitionerProfileId.From(created.Id);
        await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(id, "Hatha Yoga", "Yoga"), CancellationToken.None);
        await new ActivatePractitionerProfileHandler(repo)
            .HandleAsync(new ActivatePractitionerProfileCommand(id), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RemoveDisciplineHandler(repo)
                .HandleAsync(new RemoveDisciplineCommand(id, "Hatha Yoga"), CancellationToken.None));

        Assert.Equal("practitioner.cannot_remove_last_discipline_while_active", ex.Message);
    }

    [Fact]
    public async Task AddDiscipline_KnownName_AssignsElementFromTaxonomy()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);
        var id = PractitionerProfileId.From(created.Id);

        var result = await new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(id, "Vinyasa", "Yoga"), CancellationToken.None);

        var discipline = Assert.Single(result.Disciplines);
        Assert.Equal("Wood", discipline.Element);
    }

    [Fact]
    public async Task AddDiscipline_UnknownTaxonomyName_Throws()
    {
        var repo = new FakePractitionerProfileRepository();
        var created = await new CreatePractitionerProfileHandler(repo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);
        var id = PractitionerProfileId.From(created.Id);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new AddDisciplineHandler(repo, new FakeDisciplineTaxonomyReader())
                .HandleAsync(new AddDisciplineCommand(id, "UnknownDiscipline", "Yoga"), CancellationToken.None));

        Assert.Equal("practitioner.discipline_unknown", ex.Message);
    }
}

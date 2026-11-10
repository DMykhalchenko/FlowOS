// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using Xunit;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// #5129 — SetSlugHandler was registered in DI and called by nothing (OrphanedHandlerGuardTests held it
// as a known orphan), so it shipped with no test either. Wiring it into the profile editor is what
// makes these behaviours reachable, and the availability query is the editor's advisory pre-flight.
public sealed class SlugHandlerTests
{
    private readonly FakePractitionerProfileRepository _repository = new();

    [Fact]
    public async Task SetSlug_WritesTheNewSlug()
    {
        var profile = await AddProfileAsync("Hanna Yoga");

        await new SetSlugHandler(_repository)
            .HandleAsync(new SetSlugCommand(profile.Id, "hanna-kyiv"), CancellationToken.None);

        Assert.Equal("hanna-kyiv", profile.Slug.Value);
        Assert.True(_repository.SaveChangesCalled);
    }

    [Fact]
    public async Task SetSlug_RejectsASlugAnotherProfileHolds()
    {
        var mine = await AddProfileAsync("Hanna Yoga");
        var theirs = await AddProfileAsync("Someone Else");
        await new SetSlugHandler(_repository)
            .HandleAsync(new SetSlugCommand(theirs.Id, "taken-handle"), CancellationToken.None);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SetSlugHandler(_repository)
                .HandleAsync(new SetSlugCommand(mine.Id, "taken-handle"), CancellationToken.None));

        Assert.Equal("practitioner.slug_already_taken", error.Message);
    }

    [Fact]
    public async Task SetSlug_AcceptsTheProfilesOwnSlugUnchanged()
    {
        var profile = await AddProfileAsync("Hanna Yoga");
        var own = profile.Slug.Value;

        // Not a collision with itself — the guard excludes the owning profile by id, which is why the
        // editor may re-save «Основне» without the handle having to be different every time.
        await new SetSlugHandler(_repository)
            .HandleAsync(new SetSlugCommand(profile.Id, own), CancellationToken.None);

        Assert.Equal(own, profile.Slug.Value);
    }

    [Fact]
    public async Task SetSlug_RejectsAnInvalidShapeBeforeAnyWrite()
    {
        var profile = await AddProfileAsync("Hanna Yoga");
        var before = profile.Slug.Value;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SetSlugHandler(_repository)
                .HandleAsync(new SetSlugCommand(profile.Id, "Not A Slug!"), CancellationToken.None));

        Assert.Equal("practitioner.slug_format_invalid", error.Message);
        Assert.Equal(before, profile.Slug.Value);
        // The control that makes the assertion above mean what it says: the shape is parsed BEFORE the
        // lookup. The real EF repository calls PractitionerSlug.From inside its query predicate, so a
        // handler that looked up first would surface an EF-wrapped message instead of this code — and the
        // fake, mirroring that throw, would report the same code for the wrong reason (#5129 review).
        Assert.Equal(0, _repository.FindBySlugCalls);
    }

    [Fact]
    public async Task SetSlug_FailsWhenTheProfileIsGone()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SetSlugHandler(_repository)
                .HandleAsync(new SetSlugCommand(PractitionerProfileId.New(), "anything"), CancellationToken.None));

        Assert.Equal("practitioner.profile_not_found", error.Message);
    }

    [Fact]
    public async Task IsSlugAvailable_IsTrueForAnUnusedSlug()
    {
        var profile = await AddProfileAsync("Hanna Yoga");

        Assert.True(await new IsSlugAvailableHandler(_repository)
            .HandleAsync(new IsSlugAvailableQuery("free-handle", profile.Id), CancellationToken.None));
    }

    [Fact]
    public async Task IsSlugAvailable_IsTrueForTheCallersOwnSlug()
    {
        var profile = await AddProfileAsync("Hanna Yoga");

        Assert.True(await new IsSlugAvailableHandler(_repository)
            .HandleAsync(new IsSlugAvailableQuery(profile.Slug.Value, profile.Id), CancellationToken.None));
    }

    [Fact]
    public async Task IsSlugAvailable_IsFalseForAnotherProfilesSlug()
    {
        var mine = await AddProfileAsync("Hanna Yoga");
        var theirs = await AddProfileAsync("Someone Else");

        Assert.False(await new IsSlugAvailableHandler(_repository)
            .HandleAsync(new IsSlugAvailableQuery(theirs.Slug.Value, mine.Id), CancellationToken.None));
    }

    [Fact]
    public async Task IsSlugAvailable_IsFalseForADraftProfilesSlug()
    {
        // A Draft profile is invisible at /p/{slug} but still OWNS its handle — unlike
        // GetPublicProfileBySlugHandler, this query deliberately applies no status filter.
        var mine = await AddProfileAsync("Hanna Yoga");
        var draft = await AddProfileAsync("Not Yet Active");
        Assert.Equal(PractitionerStatus.Draft, draft.Status);

        Assert.False(await new IsSlugAvailableHandler(_repository)
            .HandleAsync(new IsSlugAvailableQuery(draft.Slug.Value, mine.Id), CancellationToken.None));
    }

    // #5229 — the public route's own reading of a malformed handle. /p/{slug} is anonymous and its
    // route captures anything without a slash, so "not a handle" is ordinary traffic, not a mistake to
    // report: it must answer exactly as an unowned handle does, and must not reach the repository at
    // all. Before this, the raw string went into a query predicate that parsed it, and EF re-wrapped
    // the throw as its own "LINQ parameter expression" message — which the page then showed a visitor.
    [Theory]
    [InlineData("ab")]
    [InlineData("-hanna")]
    [InlineData("hanna_kyiv")]
    [InlineData("спец")]
    [InlineData("")]
    public async Task GetPublicProfileBySlug_AnswersNotFoundForAMalformedHandle_WithoutThrowing(string slug)
    {
        await AddProfileAsync("Hanna Yoga");
        var before = _repository.FindBySlugCalls;

        var result = await new GetPublicProfileBySlugHandler(_repository, new FakePractitionerHiddenActors())
            .HandleAsync(new GetPublicProfileBySlugQuery(slug), CancellationToken.None);

        Assert.Null(result);

        // Not merely "no exception": the lookup must not happen. A handler that parsed and then queried
        // anyway would pass the null assertion while still putting an unparsed value on the wire.
        Assert.Equal(before, _repository.FindBySlugCalls);
    }

    // The control for the theory above. Without it, a handler that returned null unconditionally — or
    // one whose TryFrom refuses everything — would satisfy every case there and look correct.
    [Fact]
    public async Task GetPublicProfileBySlug_StillFindsAnActiveProfileByAWellFormedHandle()
    {
        var profile = await AddProfileAsync("Hanna Yoga");
        // Activation requires a discipline (practitioner.at_least_one_discipline_required) — the first
        // draft of this control skipped it and the domain refused, which is the invariant working.
        profile.AddDiscipline(new PractitionerDiscipline("Hatha Yoga", "Yoga", DisciplineElement.Earth));
        profile.Activate();

        var result = await new GetPublicProfileBySlugHandler(_repository, new FakePractitionerHiddenActors())
            .HandleAsync(new GetPublicProfileBySlugQuery(profile.Slug.Value), CancellationToken.None);

        Assert.NotNull(result);
    }

    // #10012, DEC-139 item 4 — the direct link answers for a person hidden from the CATALOGUE and answers nothing for one hidden EVERYWHERE (a locked account); not seeded fails closed (item 8).
    // Each «nothing» is read beside its «answers» on the same profile, so a handler that returned null for every reason could not pass.
    [Fact]
    public async Task GetPublicProfileBySlug_AnswersAtCatalogue_AndNothingAtEverywhere_OrWhenTheProjectionIsNotSeeded()
    {
        var profile = await AddProfileAsync("Hanna Yoga");
        profile.AddDiscipline(new PractitionerDiscipline("Hatha Yoga", "Yoga", DisciplineElement.Earth));
        profile.Activate();
        var query = new GetPublicProfileBySlugQuery(profile.Slug.Value);

        async Task<PublicPractitionerProfileDto?> Ask(FakePractitionerHiddenActors hidden) =>
            await new GetPublicProfileBySlugHandler(_repository, hidden).HandleAsync(query, CancellationToken.None);

        Assert.NotNull(await Ask(new FakePractitionerHiddenActors()));
        Assert.NotNull(await Ask(new FakePractitionerHiddenActors().Hide(profile.ActorId, HidingLevels.Catalogue)));
        Assert.Null(await Ask(new FakePractitionerHiddenActors().Hide(profile.ActorId, HidingLevels.Everywhere)));
        Assert.Null(await Ask(new FakePractitionerHiddenActors { Ready = false }));
    }

    private async Task<PractitionerProfile> AddProfileAsync(string displayName)
    {
        var profile = PractitionerProfile.Create(new PlatformActorId(Guid.NewGuid()), displayName);
        await _repository.AddAsync(profile, CancellationToken.None);
        return profile;
    }
}

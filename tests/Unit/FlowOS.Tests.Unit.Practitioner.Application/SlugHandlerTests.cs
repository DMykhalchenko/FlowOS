// SPDX-License-Identifier: Apache-2.0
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

    private async Task<PractitionerProfile> AddProfileAsync(string displayName)
    {
        var profile = PractitionerProfile.Create(new PlatformActorId(Guid.NewGuid()), displayName);
        await _repository.AddAsync(profile, CancellationToken.None);
        return profile;
    }
}

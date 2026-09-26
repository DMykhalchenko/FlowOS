using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class PracticeSettingsBodyTests : FlowOSTestContext
{
    private readonly PlatformActorId _actorId = new(Guid.NewGuid());
    private readonly FakePractitionerClient _client;

    public PracticeSettingsBodyTests()
    {
        _client = new FakePractitionerClient(_actorId);
        Services.AddSingleton<IPractitionerClient>(_client);
    }

    [Fact]
    public void NoDisciplineData_RendersFilledAssistEmptyState_NotABareLine()
    {
        // #2024 — this used to be a single bare <p class="pqs-muted">, no title/structure.
        _client.Qualities = null;

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".flow-state-panel")));
        var panel = cut.Find(".flow-state-panel");
        Assert.NotEmpty(panel.QuerySelectorAll("h2"));
        Assert.NotEmpty(panel.QuerySelectorAll("p"));
    }

    [Fact]
    public void WithDisciplineData_RendersTheList_NotTheEmptyState()
    {
        _client.Qualities = new PracticeQualitiesDto(
        [
            new DisciplineQualityDto("Vinyasa", SaturationStep: 3, HasPartialBalance: false, GlowStep: 2)
        ]);

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pq-row")));
        Assert.Empty(cut.FindAll(".flow-state-panel"));
    }

    // #6289 — each meter's name lived only in a title= on its channel, and every step inside is
    // aria-hidden: invisible on touch, and a screen reader got nothing at all.
    [Fact]
    public void Meters_AreNamedByAVisibleLegend_AndByAnAccessibleName_NotATitle()
    {
        _client.Qualities = new PracticeQualitiesDto(
        [
            new DisciplineQualityDto("Vinyasa", SaturationStep: 3, HasPartialBalance: false, GlowStep: 2)
        ]);

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pq-row")));
        var legend = cut.Find(".pq-legend").TextContent;
        Assert.Contains("Depth", legend);
        Assert.Contains("Practice", legend);

        var channels = cut.FindAll(".pq-channel");
        Assert.Equal(2, channels.Count);
        Assert.All(channels, c =>
        {
            Assert.Equal("img", c.GetAttribute("role"));
            Assert.Null(c.GetAttribute("title"));
        });
        Assert.Equal("Depth: 3 of 5", channels[0].GetAttribute("aria-label"));
        Assert.Equal("Practice: 2 of 5", channels[1].GetAttribute("aria-label"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, _actorId.Value.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PracticeSettingsBody>());
    }

    private sealed class FakePractitionerClient(PlatformActorId actorId) : IPractitionerClient
    {

        // #5129 — the owner-editable public handle. Not exercised here; the body only calls SetSlugAsync
        // when the value actually changed, so an untouched slug never reaches this.
        public Task SetSlugAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> IsSlugAvailableAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => Task.FromResult(true);
        public PracticeQualitiesDto? Qualities { get; set; }

        private readonly PractitionerProfileDto _profile = new(
            Guid.NewGuid(), actorId.Value, "Daria Koval", "daria-koval", "Active",
            Disciplines: [],
            GalleryRefs: [],
            Location: null,
            Bio: null,
            CreatedAtUtc: DateTimeOffset.UtcNow);

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId id, CancellationToken ct) =>
            Task.FromResult<PractitionerProfileDto?>(_profile);

        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId id, CancellationToken ct) =>
            Task.FromResult(Qualities);

        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId id, string displayName, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken ct) =>
            throw new NotSupportedException();
        public IReadOnlyList<FlowOS.BuildingBlocks.Domain.Taxonomy.DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];
        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetSocialLinksAsync(PlatformActorId actorId, IReadOnlyDictionary<SocialNetwork, string?> links, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId id, string? bio, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId id, string city, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId id, string displayName, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId id, string contentType, Stream stream, long size, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDefaultGalleryItemAsync(PlatformActorId id, string? itemRef, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId id, string itemRef, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}

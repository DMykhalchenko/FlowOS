using System.Globalization;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner.ContentHub;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class PractitionerContentHubPageTests : FlowOSTestContext
{
    private readonly FakePlatformContentAdminClient _client = new();
    private readonly Guid _actorId = Guid.NewGuid();

    public PractitionerContentHubPageTests()
    {
        Services.AddSingleton<IPlatformContentAdminClient>(_client);
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient());
    }

    [Fact]
    public void GetPagesFailure_ShowsErrorState_InsteadOfCrashing()
    {
        _client.ThrowOnGetPages = new InvalidOperationException("content.load_failed");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
    }

    [Fact]
    public void RendersPages_AsFlatDividedRows_WithStatusPill_NotCardsOrToolbar()
    {
        _client.Pages =
        [
            new ContentPageListItemDto(Guid.NewGuid(), "draft-page", "Draft Page", "Draft", null, DateTimeOffset.UtcNow),
        ];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Draft Page", cut.Markup));
        // Flat hairline rows + inline status pill — no card list, no panel box.
        Assert.Contains("ch-row", cut.Markup);
        Assert.Contains("ch-st", cut.Markup);
        Assert.DoesNotContain("ch-card-list", cut.Markup);
        Assert.DoesNotContain("flow-panel", cut.Markup);
        // No toolbar status-filter group and no Inspector lifecycle surface.
        Assert.DoesNotContain("flow-toolbar", cut.Markup);
        Assert.DoesNotContain("flow-inspector", cut.Markup);
        Assert.DoesNotContain("<table", cut.Markup);
    }

    [Fact]
    public void Row_LinksDirectlyToBlockEditorRoute_NoInspectorQuery()
    {
        var pageId = Guid.NewGuid();
        _client.Pages = [new ContentPageListItemDto(pageId, "draft-page", "Draft Page", "Draft", null, DateTimeOffset.UtcNow)];

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("Draft Page", cut.Markup));

        // The whole row is a single link straight into the block editor route.
        var row = cut.Find("a.ch-row");
        Assert.Equal($"/practitioner/content/{pageId}", row.GetAttribute("href"));
        // No standalone Publish/Unpublish/Archive controls and no ?id= inspector navigation.
        Assert.DoesNotContain("?id=", cut.Markup);
        Assert.DoesNotContain(">Publish<", cut.Markup);
    }

    [Fact]
    public void StatusPill_RendersLocalizedText_NotRawStatusString()
    {
        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        var uk = new CultureInfo("uk");
        CultureInfo.CurrentCulture = uk;
        CultureInfo.CurrentUICulture = uk;
        try
        {
            _client.Pages =
            [
                new ContentPageListItemDto(Guid.NewGuid(), "live-page", "Live Page", "Published", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow),
            ];

            var cut = RenderPage();

            cut.WaitForAssertion(() => Assert.Contains("Live Page", cut.Markup));
            // Localized status text, not the raw C# "Published" enum name.
            Assert.Contains("Опубліковано", cut.Markup);
            Assert.Contains("ch-st-pub", cut.Markup);
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }
    }

    [Fact]
    public void AllPagesLoaded_ShowsQuietListEndTerminus_NoLoadMore()
    {
        _client.Pages =
        [
            new ContentPageListItemDto(Guid.NewGuid(), "only-page", "Only Page", "Draft", null, DateTimeOffset.UtcNow),
        ];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ch-end", cut.Markup));
        Assert.DoesNotContain("ch-more-link", cut.Markup);
    }

    [Fact]
    public void EmptyList_ShowsQuietInlineCreateLink_NoToolbar()
    {
        _client.Pages = [];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ch-add", cut.Markup));
        var create = cut.Find("a.ch-add");
        Assert.Equal("/practitioner/content/new", create.GetAttribute("href"));
        Assert.DoesNotContain("flow-toolbar", cut.Markup);
    }

    [Fact]
    public void ActorUnresolved_ShowsSoftCompleteProfileState_NotShellForbidden()
    {
        _client.Pages = [new ContentPageListItemDto(Guid.NewGuid(), "p", "P", "Draft", null, DateTimeOffset.UtcNow)];

        var cut = RenderPageWithoutActor();

        cut.WaitForAssertion(() => Assert.Contains("ch-soft", cut.Markup));
        Assert.DoesNotContain("ch-row", cut.Markup);
        Assert.DoesNotContain("flow-state-panel", cut.Markup);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, _actorId.ToString()),
        ], "test"));
        return RenderWith(user);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPageWithoutActor()
        => RenderWith(new ClaimsPrincipal(new ClaimsIdentity([], "test")));

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderWith(ClaimsPrincipal user)
    {
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PractitionerContentHubPage>());
    }

    private sealed class FakePlatformContentAdminClient : IPlatformContentAdminClient
    {
        public List<ContentPageListItemDto> Pages { get; set; } = [];
        public InvalidOperationException? ThrowOnGetPages { get; set; }

        public Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(PlatformActorId actorId, ContentPageStatus? status, int page, int pageSize, CancellationToken ct)
        {
            if (ThrowOnGetPages is not null) throw ThrowOnGetPages;
            return Task.FromResult(new PagedResult<ContentPageListItemDto>(Pages, Pages.Count, page, pageSize));
        }

        public Task<ContentPageDto?> GetPageAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> CreatePageAsync(PlatformActorId actorId, string slug, string title, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> UpdatePageAsync(PlatformActorId actorId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<string> UploadOgImageAsync(PlatformActorId actorId, string contentType, Stream stream, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> ChangeSlugAsync(PlatformActorId actorId, Guid id, string slug, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> PublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> UnpublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> ArchiveAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();
    }

    private sealed class FakePractitionerClient : IPractitionerClient
    {

        // #5129 — the owner-editable public handle. Not exercised here; the body only calls SetSlugAsync
        // when the value actually changed, so an untouched slug never reaches this.
        public Task SetSlugAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> IsSlugAvailableAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => Task.FromResult(true);
        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<PractitionerProfileDto?>(new PractitionerProfileDto(
                Guid.NewGuid(), actorId.Value, "Practitioner", "practitioner", "Active",
                [new DisciplineDto("Yoga", "Movement", "wood")], [], null, null, DateTimeOffset.UtcNow));

        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy() => [];

        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetSocialLinksAsync(PlatformActorId actorId, IReadOnlyDictionary<SocialNetwork, string?> links, CancellationToken ct) => throw new NotSupportedException();



        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId id, string? bio, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetDefaultGalleryItemAsync(PlatformActorId actorId, string? itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<PracticeQualitiesDto?>(new PracticeQualitiesDto([]));
    }
}

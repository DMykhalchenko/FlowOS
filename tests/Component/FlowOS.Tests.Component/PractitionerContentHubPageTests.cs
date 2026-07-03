using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Media;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner.ContentHub;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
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
    public void RendersPages_AsCardList_WithLifecycleActionsAvailable()
    {
        _client.Pages =
        [
            new ContentPageListItemDto(Guid.NewGuid(), "draft-page", "Draft Page", "Draft", null, DateTimeOffset.UtcNow),
        ];

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("Draft Page", cut.Markup));
        Assert.DoesNotContain("<table", cut.Markup);
    }

    [Fact]
    public void SelectingPage_ThenPublish_CallsPublishAndUpdatesInspector()
    {
        var pageId = Guid.NewGuid();
        _client.Pages = [new ContentPageListItemDto(pageId, "draft-page", "Draft Page", "Draft", null, DateTimeOffset.UtcNow)];

        // Navigate before render so Id is set from the query string (mirrors admin ContentHubPageTests
        // — SupplyParameterFromQuery doesn't re-bind on a post-render NavigateTo without a Router in bUnit).
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/practitioner/content?id={pageId}");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("Publish", cut.Markup));

        var publishButton = cut.FindAll(".flow-inspector-body button").First(b => b.TextContent.Trim() == "Publish");
        publishButton.Click();

        cut.WaitForAssertion(() => Assert.True(_client.PublishCalled));
    }

    [Fact]
    public void StatusFilter_Draft_RequestsDraftStatusFromClient()
    {
        _client.Pages = [];
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotNull(_client.LastRequestedStatus is null ? "seeded" : null));

        var draftFilterButton = cut.FindAll("button").First(b => b.TextContent.Trim() == "Draft");
        draftFilterButton.Click();

        cut.WaitForAssertion(() => Assert.Equal(ContentPageStatus.Draft, _client.LastRequestedStatus));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, _actorId.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PractitionerContentHubPage>());
    }

    private sealed class FakePlatformContentAdminClient : IPlatformContentAdminClient
    {
        public List<ContentPageListItemDto> Pages { get; set; } = [];
        public InvalidOperationException? ThrowOnGetPages { get; set; }
        public ContentPageStatus? LastRequestedStatus { get; private set; }
        public bool PublishCalled { get; private set; }

        public Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(PlatformActorId actorId, ContentPageStatus? status, int page, int pageSize, CancellationToken ct)
        {
            LastRequestedStatus = status;
            if (ThrowOnGetPages is not null) throw ThrowOnGetPages;
            return Task.FromResult(new PagedResult<ContentPageListItemDto>(Pages, Pages.Count, page, pageSize));
        }

        public Task<ContentPageDto?> GetPageAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> CreatePageAsync(PlatformActorId actorId, string slug, string title, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> UpdatePageAsync(PlatformActorId actorId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> ChangeSlugAsync(PlatformActorId actorId, Guid id, string slug, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> PublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
        {
            PublishCalled = true;
            var p = Pages.First(x => x.Id == id);
            return Task.FromResult(new ContentPageDto(p.Id, p.Slug, p.Title, [], null, null, null, "Published", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        }

        public Task<ContentPageDto> UnpublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> ArchiveAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();
    }

    private sealed class FakePractitionerClient : IPractitionerClient
    {
        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<PractitionerProfileDto?>(new PractitionerProfileDto(
                Guid.NewGuid(), actorId.Value, "Practitioner", "practitioner", "Active", null,
                [new DisciplineDto("Yoga", "Movement", "wood")], [], null, DateTimeOffset.UtcNow));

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

        public Task<PractitionerProfileDto> SetAvatarAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> ClearAvatarAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<PracticeQualitiesDto?>(new PracticeQualitiesDto([]));
    }
}

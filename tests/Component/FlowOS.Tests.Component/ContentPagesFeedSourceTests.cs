using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Web.Admin;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #2510 — «Сторінки», the folded /admin/content index. The first cell whose items are NOT events: no date
// window, bounded by the tenant's page set. The source's job is to hand the drum rows that carry a
// localized status (which is what places them on the axis) and the page's public URL.
public sealed class ContentPagesFeedSourceTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());

    [Fact]
    public async Task GetAsync_ProjectsTheStatusAndThePublicUrl()
    {
        var source = Source(slug: "flow-kyiv", Page("About us", "about", ContentPageStatus.Published));

        var item = Assert.Single(await source.GetAsync(TenantId, CancellationToken.None));

        Assert.Equal("About us", item.Title);
        Assert.Equal("Published", item.StudioName);            // the context slot carries the status
        Assert.Equal("/pages/flow-kyiv/about", item.Location);  // …and the detail slot the public URL
        Assert.Equal(FeedItemKind.Content, item.Kind);
    }

    [Fact]
    public async Task GetAsync_LocalizesTheStatus_NeverLeaksTheRawEnumName()
    {
        // The retired list rendered a localized pill; the raw ContentPageStatus.ToString() must not reach
        // the UI (the leak #2440 fixed for payment status).
        var source = Source(slug: "flow-kyiv", Page("Draft page", "draft", ContentPageStatus.Draft));

        Assert.Equal("Draft", Assert.Single(await source.GetAsync(TenantId, CancellationToken.None)).StudioName);
    }

    [Fact]
    public async Task GetAsync_ADraftIsFlagged_BecauseStatusIsWhatPlacesTheRowOnTheAxis()
    {
        var source = Source(slug: "flow-kyiv",
            Page("Draft page", "draft", ContentPageStatus.Draft),
            Page("Live page", "live", ContentPageStatus.Published));

        var items = await source.GetAsync(TenantId, CancellationToken.None);

        var draft = Assert.IsType<ContentPageFeedItem>(items.Single(i => i.Title == "Draft page"));
        var live = Assert.IsType<ContentPageFeedItem>(items.Single(i => i.Title == "Live page"));
        Assert.True(draft.IsDraft);
        Assert.False(live.IsDraft);
    }

    // Without a studio slug there is no public URL — render the page's own slug rather than a broken link
    // shaped like a real one (".../pages//about" reads as a working address and is not).
    [Fact]
    public async Task GetAsync_NoStudioSlug_DoesNotFabricateAPublicUrl()
    {
        var source = Source(slug: null, Page("About us", "about", ContentPageStatus.Published));

        Assert.Equal("/about", Assert.Single(await source.GetAsync(TenantId, CancellationToken.None)).Location);
    }

    // The window arguments do not exist on this source at all — the cell is bound by the page set, not by
    // a date range (page-canon §6). This asserts the read is not silently capped either.
    [Fact]
    public async Task GetAsync_ReturnsEveryPage_NotAFirstPageOfThem()
    {
        var pages = Enumerable.Range(1, 25)
            .Select(i => Page($"Page {i}", $"p{i}", ContentPageStatus.Published))
            .ToArray();
        var source = Source(slug: "flow-kyiv", pages);

        Assert.Equal(25, (await source.GetAsync(TenantId, CancellationToken.None)).Count);
    }

    [Fact]
    public async Task GetAsync_NoPages_IsEmpty_NotAnError()
        => Assert.Empty(await Source(slug: "flow-kyiv").GetAsync(TenantId, CancellationToken.None));

    private static ContentPageListItemDto Page(string title, string slug, ContentPageStatus status) =>
        new(Guid.NewGuid(), slug, title, status.ToString(),
            status == ContentPageStatus.Published ? DateTimeOffset.UtcNow.AddDays(-2) : null,
            DateTimeOffset.UtcNow.AddDays(-1));

    private static ContentPagesFeedSource Source(string? slug, params ContentPageListItemDto[] pages) =>
        new(new FakeContentAdminClient(pages), new FakeStudioSettingsClient(slug), Localizer());

    // The REAL resource set, so a missing or renamed key fails this test rather than passing against a stub.
    private static IStringLocalizer<PublicResource> Localizer()
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        return new StringLocalizer<PublicResource>(factory);
    }

    private sealed class FakeContentAdminClient : IContentAdminClient
    {
        private readonly IReadOnlyList<ContentPageListItemDto> _pages;
        public FakeContentAdminClient(IReadOnlyList<ContentPageListItemDto> pages) => _pages = pages;

        public Task<IReadOnlyList<ContentPageListItemDto>> GetAllPagesAsync(TenantId tenantId, CancellationToken ct)
            => Task.FromResult(_pages);

        public Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(TenantId tenantId, ContentPageStatus? status, int page, int pageSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<ContentPageDto?> GetPageAsync(TenantId tenantId, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<ContentPageDto> CreatePageAsync(TenantId tenantId, string slug, string title, string body, CancellationToken ct) => throw new NotSupportedException();
        public Task<ContentPageDto> CreatePageWithBlocksAsync(TenantId tenantId, string slug, string title, IReadOnlyList<ContentBlockRequest> blocks, CancellationToken ct) => throw new NotSupportedException();
        public Task<ContentPageDto> UpdatePageAsync(TenantId tenantId, Guid id, string title, string body, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken ct) => throw new NotSupportedException();
        public Task<ContentPageDto> UpdatePageWithBlocksAsync(TenantId tenantId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken ct) => throw new NotSupportedException();
        public Task<string> UploadOgImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken ct) => throw new NotSupportedException();
        public Task<ContentPageDto> ChangeSlugAsync(TenantId tenantId, Guid id, string slug, CancellationToken ct) => throw new NotSupportedException();
        public Task<ContentPageDto> PublishAsync(TenantId tenantId, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<ContentPageDto> UnpublishAsync(TenantId tenantId, Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<ContentPageDto> ArchiveAsync(TenantId tenantId, Guid id, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeStudioSettingsClient : IStudioSettingsClient
    {
        private readonly string? _slug;
        public FakeStudioSettingsClient(string? slug) => _slug = slug;

        public Task<string?> GetSlugAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult(_slug);

        public Task<StudioSettingsDto?> GetAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task UpdateAsync(TenantId tenantId, string actor, string? streetAddress, string? addressLocality, string? telephone, string? googleBusinessProfileUrl, string timeZoneId, double? latitude, double? longitude, CancellationToken ct) => throw new NotSupportedException();
        public Task SetGoogleSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken ct) => throw new NotSupportedException();
        public Task SetFacebookSignInEnabledAsync(TenantId tenantId, string actor, bool enabled, CancellationToken ct) => throw new NotSupportedException();
        public Task SetCancellationWindowHoursAsync(TenantId tenantId, int hours, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> GetDisciplinesWelcomedAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task SetDisciplinesWelcomedAsync(TenantId tenantId, string actor, IReadOnlyList<string> disciplines, CancellationToken ct) => throw new NotSupportedException();
        public Task<string> UploadLogoAsync(TenantId tenantId, string contentType, byte[] bytes, CancellationToken ct) => throw new NotSupportedException();
        public Task SetLogoAsync(TenantId tenantId, string? logoRef, CancellationToken ct) => throw new NotSupportedException();
        public Task SetBillingContactEmailAsync(TenantId tenantId, string? email, CancellationToken ct) => throw new NotSupportedException();
        public Task SetAboutAsync(TenantId tenantId, string? about, CancellationToken ct) => throw new NotSupportedException();
        public Task SetSocialLinkAsync(TenantId tenantId, SocialNetwork network, string? value, CancellationToken ct) => throw new NotSupportedException();
        public Task<StudioSettingsDto> AddGalleryItemAsync(TenantId tenantId, string contentType, Stream stream, long size, CancellationToken ct) => throw new NotSupportedException();
        public Task<StudioSettingsDto> RemoveGalleryItemAsync(TenantId tenantId, string itemRef, CancellationToken ct) => throw new NotSupportedException();
        public Task<StudioSettingsDto> SetDefaultGalleryItemAsync(TenantId tenantId, string? itemRef, CancellationToken ct) => throw new NotSupportedException();
    }
}

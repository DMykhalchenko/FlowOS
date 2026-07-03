using System.Globalization;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Components.Pages.Admin.Content;
using FlowOS.Web.ContentHub;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class ContentHubPageTests : FlowOSTestContext
{
    private readonly FakeContentAdminClient _contentClient = new();

    public ContentHubPageTests()
    {
        Services.AddSingleton<IContentAdminClient>(_contentClient);
        Services.AddSingleton<ITenantRepository>(new FakeTenantRepository());
    }

    [Fact]
    public void GetPagesFailure_ShowsErrorState_InsteadOfCrashing()
    {
        _contentClient.ThrowOnGetPages = new InvalidOperationException("content.load_failed");

        var cut = RenderPage(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
    }

    [Fact]
    public void RendersPages_AsFlatDividedRows_WithStatusPill_NotCardsOrToolbar()
    {
        _contentClient.Pages =
        [
            new ContentPageListItemDto(Guid.NewGuid(), "about", "About Us", "Draft", null, DateTimeOffset.UtcNow),
        ];

        var cut = RenderPage(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("About Us", cut.Markup));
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
        _contentClient.Pages = [new ContentPageListItemDto(pageId, "about", "About Us", "Draft", null, DateTimeOffset.UtcNow)];

        var cut = RenderPage(Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.Contains("About Us", cut.Markup));

        // The whole row is a single link straight into the admin block editor route.
        var row = cut.Find("a.ch-row");
        Assert.Equal($"/admin/content/{pageId}", row.GetAttribute("href"));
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
            _contentClient.Pages =
            [
                new ContentPageListItemDto(Guid.NewGuid(), "pricing", "Pricing", "Published", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow),
            ];

            var cut = RenderPage(Guid.NewGuid());

            cut.WaitForAssertion(() => Assert.Contains("Pricing", cut.Markup));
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
        _contentClient.Pages =
        [
            new ContentPageListItemDto(Guid.NewGuid(), "about", "About Us", "Draft", null, DateTimeOffset.UtcNow),
        ];

        var cut = RenderPage(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("ch-end", cut.Markup));
        Assert.DoesNotContain("ch-more-link", cut.Markup);
    }

    [Fact]
    public void EmptyList_ShowsQuietInlineCreateLink_NoToolbar()
    {
        _contentClient.Pages = [];

        var cut = RenderPage(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("ch-add", cut.Markup));
        var create = cut.Find("a.ch-add");
        Assert.Equal("/admin/content/new", create.GetAttribute("href"));
        Assert.DoesNotContain("flow-toolbar", cut.Markup);
    }

    [Fact]
    public void TenantUnresolved_ShowsSoftState_NotBoxedForbiddenPanel()
    {
        _contentClient.Pages = [new ContentPageListItemDto(Guid.NewGuid(), "about", "About Us", "Draft", null, DateTimeOffset.UtcNow)];

        var cut = RenderPage(tenantId: null);

        cut.WaitForAssertion(() => Assert.Contains("ch-soft", cut.Markup));
        Assert.DoesNotContain("ch-row", cut.Markup);
        Assert.DoesNotContain("flow-state-panel", cut.Markup);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid? tenantId)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, "Admin"),
            new(ClaimTypes.Role, FlowOSRoles.Host)
        };
        if (tenantId is { } id)
            claims.Add(new Claim("tenant_id", id.ToString()));

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<ContentHubPage>());
    }

    private sealed class FakeContentAdminClient : IContentAdminClient
    {
        public IReadOnlyList<ContentPageListItemDto> Pages { get; set; } = [];
        public InvalidOperationException? ThrowOnGetPages { get; set; }

        public Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(
            TenantId tenantId, ContentPageStatus? status, int page, int pageSize, CancellationToken cancellationToken)
        {
            if (ThrowOnGetPages is not null) throw ThrowOnGetPages;
            var filtered = status is null
                ? Pages
                : Pages.Where(p => p.Status == status.ToString()).ToList();
            return Task.FromResult(new PagedResult<ContentPageListItemDto>([.. filtered], filtered.Count, page, pageSize));
        }

        public Task<ContentPageDto?> GetPageAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
            => Task.FromResult<ContentPageDto?>(null);

        public Task<ContentPageDto> CreatePageAsync(TenantId tenantId, string slug, string title, string body, CancellationToken cancellationToken)
            => Task.FromResult(MakeDto(Guid.NewGuid(), slug, title, "Draft"));

        public Task<ContentPageDto> CreatePageWithBlocksAsync(TenantId tenantId, string slug, string title, IReadOnlyList<ContentBlockRequest> blocks, CancellationToken cancellationToken)
            => Task.FromResult(MakeDto(Guid.NewGuid(), slug, title, "Draft"));

        public Task<ContentPageDto> UpdatePageAsync(TenantId tenantId, Guid id, string title, string body, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken cancellationToken)
            => Task.FromResult(MakeDto(id, "slug", title, "Draft"));

        public Task<ContentPageDto> UpdatePageWithBlocksAsync(TenantId tenantId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken cancellationToken)
            => Task.FromResult(MakeDto(id, "slug", title, "Draft"));

        public Task<ContentPageDto> ChangeSlugAsync(TenantId tenantId, Guid id, string slug, CancellationToken cancellationToken)
            => Task.FromResult(MakeDto(id, slug, "Title", "Draft"));

        public Task<ContentPageDto> PublishAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
            => Task.FromResult(MakeDto(id, "slug", "Title", "Published"));

        public Task<ContentPageDto> UnpublishAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
            => Task.FromResult(MakeDto(id, "slug", "Title", "Draft"));

        public Task<ContentPageDto> ArchiveAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
            => Task.FromResult(MakeDto(id, "slug", "Title", "Archived"));

        private static ContentPageDto MakeDto(Guid id, string slug, string title, string status)
            => new(id, slug, title, [], null, null, null, status, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
    }

    private sealed class FakeTenantRepository : ITenantRepository
    {
        public Task<Tenant?> FindAsync(TenantId id, CancellationToken cancellationToken)
            => Task.FromResult<Tenant?>(null);

        public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken cancellationToken)
            => Task.FromResult<Tenant?>(null);

        public Task AddAsync(Tenant tenant, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken cancellationToken)
            => Task.CompletedTask;
    }
}

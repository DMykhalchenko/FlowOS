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
using Radzen;

namespace FlowOS.Tests.Component;

public sealed class ContentHubPageTests : FlowOSTestContext
{
    private readonly FakeContentAdminClient _contentClient = new();

    public ContentHubPageTests()
    {
        Services.AddRadzenComponents();
        Services.AddSingleton<IContentAdminClient>(_contentClient);
        Services.AddSingleton<ITenantRepository>(new FakeTenantRepository());
    }

    [Fact]
    public void Should_Render_Forbidden_When_No_Tenant()
    {
        var cut = RenderPage(tenantId: null);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Access unavailable", cut.Markup);
            Assert.DoesNotContain("flow-table", cut.Markup);
        });
    }

    [Fact]
    public void Should_Render_Empty_State_When_No_Pages()
    {
        var cut = RenderPage(Guid.NewGuid());

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("No content pages yet", cut.Markup);
            Assert.DoesNotContain("flow-table", cut.Markup);
        });
    }

    [Fact]
    public void Should_Render_List_When_Pages_Exist()
    {
        _contentClient.Pages = [
            new ContentPageListItemDto(Guid.NewGuid(), "about", "About Us", "Draft", null, DateTimeOffset.UtcNow),
            new ContentPageListItemDto(Guid.NewGuid(), "pricing", "Pricing", "Published", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow)
        ];

        var cut = RenderPage(Guid.NewGuid());

        // Slugs are shown only in the Inspector (not in list columns)
        cut.WaitForAssertion(() =>
        {
            Assert.Contains("About Us", cut.Markup);
            Assert.Contains("Pricing", cut.Markup);
        });
    }

    [Fact]
    public void Should_Show_Publish_Button_For_Draft_Pages()
    {
        _contentClient.Pages = [
            new ContentPageListItemDto(Guid.NewGuid(), "about", "About", "Draft", null, DateTimeOffset.UtcNow)
        ];

        var cut = RenderPage(Guid.NewGuid());

        cut.WaitForAssertion(() =>
            Assert.Contains("Publish", cut.Markup));
    }

    [Fact]
    public void Should_Show_Unpublish_Button_For_Published_Pages()
    {
        var pageId = Guid.NewGuid();
        _contentClient.Pages = [
            new ContentPageListItemDto(pageId, "about", "About", "Published", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow)
        ];

        // Navigate before render so Id is set from query string; LoadPageAsync then sets _selectedPage
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/content?id={pageId}");
        var cut = RenderPage(Guid.NewGuid());

        cut.WaitForAssertion(() =>
            Assert.Contains("Unpublish", cut.Markup));
    }

    [Fact]
    public void Should_Not_Show_Archive_Action_Button_For_Archived_Pages()
    {
        _contentClient.Pages = [
            new ContentPageListItemDto(Guid.NewGuid(), "about", "About", "Archived", null, DateTimeOffset.UtcNow)
        ];

        var cut = RenderPage(Guid.NewGuid());

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Archived", cut.Markup);
            Assert.DoesNotContain(">Archive<", cut.Markup);
        });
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
        public bool ThrowOnMutation { get; set; }

        public Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(
            TenantId tenantId, ContentPageStatus? status, int page, int pageSize, CancellationToken cancellationToken)
        {
            var filtered = status is null
                ? Pages
                : Pages.Where(p => p.Status == status.ToString()).ToList();
            return Task.FromResult(new PagedResult<ContentPageListItemDto>([.. filtered], filtered.Count, page, pageSize));
        }

        public Task<ContentPageDto?> GetPageAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
            => Task.FromResult<ContentPageDto?>(null);

        public Task<ContentPageDto> CreatePageAsync(TenantId tenantId, string slug, string title, string body, CancellationToken cancellationToken)
        {
            if (ThrowOnMutation) throw new InvalidOperationException("Unexpected error occurred.");
            return Task.FromResult(MakeDto(Guid.NewGuid(), slug, title, "Draft"));
        }

        public Task<ContentPageDto> CreatePageWithBlocksAsync(TenantId tenantId, string slug, string title, IReadOnlyList<ContentBlockRequest> blocks, CancellationToken cancellationToken)
        {
            if (ThrowOnMutation) throw new InvalidOperationException("Unexpected error occurred.");
            return Task.FromResult(MakeDto(Guid.NewGuid(), slug, title, "Draft"));
        }

        public Task<ContentPageDto> UpdatePageAsync(TenantId tenantId, Guid id, string title, string body, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken cancellationToken)
        {
            if (ThrowOnMutation) throw new InvalidOperationException("Unexpected error occurred.");
            return Task.FromResult(MakeDto(id, "slug", title, "Draft"));
        }

        public Task<ContentPageDto> UpdatePageWithBlocksAsync(TenantId tenantId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken cancellationToken)
        {
            if (ThrowOnMutation) throw new InvalidOperationException("Unexpected error occurred.");
            return Task.FromResult(MakeDto(id, "slug", title, "Draft"));
        }

        public Task<ContentPageDto> ChangeSlugAsync(TenantId tenantId, Guid id, string slug, CancellationToken cancellationToken)
        {
            if (ThrowOnMutation) throw new InvalidOperationException("content.slug_taken");
            return Task.FromResult(MakeDto(id, slug, "Title", "Draft"));
        }

        public Task<ContentPageDto> PublishAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
        {
            if (ThrowOnMutation) throw new InvalidOperationException("Unexpected error occurred.");
            return Task.FromResult(MakeDto(id, "slug", "Title", "Published"));
        }

        public Task<ContentPageDto> UnpublishAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
        {
            if (ThrowOnMutation) throw new InvalidOperationException("Unexpected error occurred.");
            return Task.FromResult(MakeDto(id, "slug", "Title", "Draft"));
        }

        public Task<ContentPageDto> ArchiveAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
        {
            if (ThrowOnMutation) throw new InvalidOperationException("Unexpected error occurred.");
            return Task.FromResult(MakeDto(id, "slug", "Title", "Archived"));
        }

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

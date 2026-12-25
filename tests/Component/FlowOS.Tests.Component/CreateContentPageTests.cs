using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Admin.Content;
using FlowOS.Web.ContentHub;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Components.Routing;

namespace FlowOS.Tests.Component;

public sealed class CreateContentPageTests : FlowOSTestContext
{
    private readonly FakeContentAdminClient _contentClient = new();

    public CreateContentPageTests()
    {
        JSInterop.SetupModule($"./js/reveal.js?v={FlowOS.Web.AssetVersion.Current}").Mode = Bunit.JSRuntimeMode.Loose;
        Services.AddSingleton<IContentAdminClient>(_contentClient);
        BrowserCannotOrderFormFields();
    }

    // D52-M2 (#9665, layer 5) — the reduced preview of the page at the right of the form: name, address, the first blocks, on every edit.
    [Fact]
    public void PreviewCard_FollowsTheTitleSlugAndBlocks()
    {
        var cut = RenderPage();
        var card = () => cut.Find(".flow-create-summary").TextContent;
        Assert.Contains("No blocks yet", card());
        Assert.Contains("This is how the page will look on the public site.", card());

        cut.Find("input[name=content-title]").Change("About Us");
        cut.Find("input[name=content-slug]").Change("about-us");
        cut.Find("textarea").Change("We are a small studio for **yoga** and breathing.");

        Assert.Contains("About Us", card());
        Assert.Contains("…/about-us", card());
        Assert.Contains("We are a small studio for yoga and breathing.", card());
        Assert.DoesNotContain("No blocks yet", card());
    }

    [Fact]
    public void Should_Show_Validation_Error_When_Title_Missing_On_Submit()
    {
        var cut = RenderPage();

        cut.Find("form").Submit();   // save now lives in the contextual dock; the EditForm still submits on form submit (#2065)

        Assert.Contains("Title is required", cut.Markup);
    }

    [Fact]
    public void Should_Show_Validation_Error_When_Slug_Missing_On_Submit()
    {
        var cut = RenderPage();

        cut.Find("input[name=content-title]").Change("About Us");
        cut.Find("form").Submit();   // save now lives in the contextual dock; the EditForm still submits on form submit (#2065)

        Assert.Contains("Slug is required", cut.Markup);
    }

    [Fact]
    public void Should_Navigate_To_List_After_Successful_Create()
    {
        var cut = RenderPage();

        cut.Find("input[name=content-title]").Change("About Us");
        cut.Find("input[name=content-slug]").Change("about-us");
        cut.Find("form").Submit();   // save now lives in the contextual dock; the EditForm still submits on form submit (#2065)

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.Contains("/admin/content", nav.Uri);
    }

    [Fact]
    public void Should_Preserve_Inputs_When_Api_Returns_Error()
    {
        _contentClient.ThrowOnCreate = true;
        var cut = RenderPage();

        cut.Find("input[name=content-title]").Change("About Us");
        cut.Find("input[name=content-slug]").Change("about-us");
        cut.Find("form").Submit();   // save now lives in the contextual dock; the EditForm still submits on form submit (#2065)

        Assert.Equal("About Us", cut.Find("input[name=content-title]").GetAttribute("value"));
        Assert.Contains("unexpected error", cut.Markup, StringComparison.OrdinalIgnoreCase);
        // #13490 — the refusal is drawn at the foot of the form, under the dock on a phone: the page brings it into view.
        cut.WaitForAssertion(() => Assert.Contains(JSInterop.Invocations, i => i.Identifier == "import" && i.Arguments[0] is string path && path.Contains("reveal.js")));
    }

    [Fact]
    public void Should_Show_Forbidden_When_No_Tenant()
    {
        var cut = RenderPage(includeTenant: false);

        Assert.Contains("Access unavailable", cut.Markup);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(bool includeTenant = true)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, "Admin"),
            new(ClaimTypes.Role, FlowOSRoles.Host)
        };
        if (includeTenant)
            claims.Add(new Claim("tenant_id", Guid.NewGuid().ToString()));

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateContentPage>());
    }

    private sealed class FakeContentAdminClient : IContentAdminClient
    {
        public bool ThrowOnCreate { get; set; }

        public Task<IReadOnlyList<ContentPageListItemDto>> GetAllPagesAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult<IReadOnlyList<ContentPageListItemDto>>([]);


        public Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(
            TenantId tenantId, ContentPageStatus? status, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<ContentPageListItemDto>([], 0, page, pageSize));

        public Task<ContentPageDto?> GetPageAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
            => Task.FromResult<ContentPageDto?>(null);

        public Task<ContentPageDto> CreatePageAsync(TenantId tenantId, string slug, string title, string body, CancellationToken cancellationToken)
        {
            if (ThrowOnCreate) throw new InvalidOperationException("Unexpected error occurred.");
            return Task.FromResult(new ContentPageDto(
                Guid.NewGuid(), slug, title, [], null, null, null, "Draft", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        }

        public Task<ContentPageDto> CreatePageWithBlocksAsync(TenantId tenantId, string slug, string title, IReadOnlyList<ContentBlockRequest> blocks, CancellationToken cancellationToken)
        {
            if (ThrowOnCreate) throw new InvalidOperationException("Unexpected error occurred.");
            return Task.FromResult(new ContentPageDto(
                Guid.NewGuid(), slug, title, [], null, null, null, "Draft", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        }

        public Task<ContentPageDto> UpdatePageAsync(TenantId tenantId, Guid id, string title, string body, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ContentPageDto> UpdatePageWithBlocksAsync(TenantId tenantId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string> UploadOgImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ContentPageDto> ChangeSlugAsync(TenantId tenantId, Guid id, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ContentPageDto> PublishAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ContentPageDto> UnpublishAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ContentPageDto> ArchiveAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}

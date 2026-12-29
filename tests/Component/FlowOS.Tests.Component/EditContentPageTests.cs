using System.Globalization;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Admin.Content;
using FlowOS.Web.ContentHub;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2225 — every state-changing content action (Publish / Unpublish / Archive / slug-change) must be
// gated by an explicit confirmation, and editing a Published page must warn that changes go live.
public sealed class EditContentPageTests : FlowOSTestContext
{
    private readonly FakeContentAdminClient _client = new();
    private readonly Guid _pageId = Guid.NewGuid();

    public EditContentPageTests()
    {
        JSInterop.SetupModule($"./js/reveal.js?v={FlowOS.Web.AssetVersion.Current}").Mode = Bunit.JSRuntimeMode.Loose;
        Services.AddSingleton<IContentAdminClient>(_client);
    }

    [Fact]
    public void ClickingPublish_RequiresExplicitConfirm_BeforeCallingClient()
    {
        _client.Page = MakePage(_pageId, "about", "About Us", "Draft");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("About Us", cut.Markup));

        cut.FindAll("button").First(b => b.TextContent.Contains("Publish")).Click();

        cut.WaitForAssertion(() => Assert.Contains("cf-confirm-row", cut.Markup));
        Assert.False(_client.PublishCalled);
        Assert.Contains("Publish this page", cut.Markup);

        cut.FindAll("button").First(b => b.TextContent.Contains("Yes")).Click();

        cut.WaitForAssertion(() => Assert.True(_client.PublishCalled));
    }

    // #10732 (audit class К5) — a failed read is an error with a retry, never «not found» and never a blank form; the retry fills the page once the read works.
    [Fact]
    public void WhenTheReadFails_ShowsAnErrorWithARetry_NotNotFound_ThenTheRetryFillsThePage()
    {
        _client.Page = MakePage(_pageId, "about", "About Us", "Draft");
        _client.FailingReads = 1;

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert] button")));
        Assert.DoesNotContain("does not exist", cut.Markup);
        Assert.Empty(cut.FindAll("input[name=content-title]"));

        cut.Find("[role=alert] button").Click();

        cut.WaitForAssertion(() => Assert.Equal("About Us", cut.Find("input[name=content-title]").GetAttribute("value")));
    }

    [Fact]
    public void ClickingArchive_ThenNo_DoesNotCallClient()
    {
        _client.Page = MakePage(_pageId, "about", "About Us", "Draft");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("About Us", cut.Markup));

        cut.FindAll("button").First(b => b.TextContent.Contains("Archive")).Click();
        cut.WaitForAssertion(() => Assert.Contains("cf-confirm-row", cut.Markup));

        cut.FindAll("button").First(b => b.TextContent.Contains("No")).Click();

        cut.WaitForAssertion(() => Assert.DoesNotContain("cf-confirm-row", cut.Markup));
        Assert.False(_client.ArchiveCalled);
    }

    [Fact]
    public void ClickingUnpublish_OnPublishedPage_RequiresConfirm()
    {
        _client.Page = MakePage(_pageId, "about", "About Us", "Published");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("About Us", cut.Markup));

        cut.FindAll("button").First(b => b.TextContent.Contains("Unpublish")).Click();

        cut.WaitForAssertion(() => Assert.Contains("cf-confirm-row", cut.Markup));
        Assert.False(_client.UnpublishCalled);

        cut.FindAll("button").First(b => b.TextContent.Contains("Yes")).Click();
        cut.WaitForAssertion(() => Assert.True(_client.UnpublishCalled));
    }

    [Fact]
    public void ChangingSlug_ShowsWarning_AndBlocksSaveUntilAcknowledged()
    {
        // #5611 — Save moved off the page (no more `.flow-form-actions button`) and onto the shell
        // dock's own Save key, so the "still blocked" assertion reads the dock's own key state via
        // ShellDockState — same pattern as DockSaveRepaintsTheBodyTests — rather than a page-local CSS
        // selector.
        _client.Page = MakePage(_pageId, "about", "About Us", "Draft");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("About Us", cut.Markup));

        var dock = Services.GetRequiredService<ShellDockState>();

        cut.Find("input[name='content-slug']").Change("new-slug");

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("cf-slug-warn", cut.Markup);
            Assert.False(dock.Current!.Keys!.First(k => k.IconName == "save").Enabled);
        });

        cut.Find(".cf-slug-warn input[type='checkbox']").Change(true);

        cut.WaitForAssertion(() =>
            Assert.True(dock.Current!.Keys!.First(k => k.IconName == "save").Enabled));
    }

    // #8110 (D45-V3) — the form carries FlowFormSummary: a submit with two empty required fields names both of them.
    [Fact]
    public void ASubmitWithTheTitleAndTheSlugEmpty_NamesBothInTheFormSummary()
    {
        JSInterop.SetupModule($"./js/form-order.js?v={FlowOS.Web.AssetVersion.Current}")
            .Setup<string[]>("orderByDocument", _ => true)
            .SetException(new Microsoft.JSInterop.JSException("no script"));   // «the browser cannot say»: the summary keeps the order of drawing
        _client.Page = MakePage(_pageId, "about", "About Us", "Draft");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("About Us", cut.Markup));

        cut.Find("input[name=content-title]").Change("");
        cut.Find("input[name='content-slug']").Change("");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=form-summary] a.ffs-link").Count));
    }

    // #2270 — the SEO preview must actually be wired into the page and reflect the field as committed
    // (FlowLineField binds on change/blur, not oninput — see FlowLineField.razor's own comment), not
    // just exist as an isolated component (SeoPreviewCardTests covers the fallback logic in isolation).
    [Fact]
    public void SeoPreview_ReflectsMetaTitleField_OnCommit()
    {
        _client.Page = MakePage(_pageId, "about", "About Us", "Draft");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("About Us", cut.Markup));

        // Before typing a MetaTitle, the preview falls back to the page Title.
        Assert.Equal("About Us", cut.Find(".seopv-serp-title").TextContent.Trim());

        cut.Find("input[name='content-meta-title']").Change("About Sunrise Yoga Studio");

        cut.WaitForAssertion(() =>
            Assert.Equal("About Sunrise Yoga Studio", cut.Find(".seopv-serp-title").TextContent.Trim()));
    }

    // #3760 — the badge must go through the same "ContentPage.*" localization keys as the feed
    // (ContentPagesFeedSource.LocalizeStatus), not print the raw enum name, in a Ukrainian interface.
    [Fact]
    public void StatusBadge_IsLocalized_InUkrainian()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("uk");
            _client.Page = MakePage(_pageId, "about", "About Us", "Draft");
            var cut = RenderPage();

            cut.WaitForAssertion(() =>
                Assert.Equal("Чернетка", cut.Find(".flow-status-badge").TextContent.Trim()));
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public void PublishedPage_ShowsEditLiveWarning()
    {
        _client.Page = MakePage(_pageId, "about", "About Us", "Published");
        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("cf-live-warn", cut.Markup);
            Assert.Contains("published", cut.Markup, StringComparison.OrdinalIgnoreCase);
        });
    }

    // #4846 — the OG image field keeps its manual-URL fallback: typing directly into it still ends up
    // in the model that Save reads, with no picker interaction at all.
    [Fact]
    public void OgImageUrl_ManualEntry_StillWorks()
    {
        _client.Page = MakePage(_pageId, "about", "About Us", "Draft");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("About Us", cut.Markup));

        cut.Find("input[name='content-og-image']").Change("https://example.test/hand-typed.png");

        cut.WaitForAssertion(() =>
            Assert.Equal("https://example.test/hand-typed.png", cut.Find("input[name='content-og-image']").GetAttribute("value")));
    }

    // #4846 — picking a thumbnail from the page's own Image block writes that ref straight into the
    // OgImageUrl field, no round trip.
    [Fact]
    public void OgImagePicker_PickingExistingBlockImage_SetsOgImageUrlField()
    {
        _client.Page = MakePageWithImageBlock(_pageId, "about", "About Us", "/media/t.aaa111.bbb222");
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("About Us", cut.Markup));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ogp-thumb")));
        cut.Find(".ogp-thumb").Click();

        cut.WaitForAssertion(() =>
            Assert.Equal("/media/t.aaa111.bbb222", cut.Find("input[name='content-og-image']").GetAttribute("value")));
    }

    // #4846 — uploading writes the client's returned URL into the same field.
    [Fact]
    public void OgImagePicker_Upload_SetsOgImageUrlField()
    {
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetResult(true);
        JSInterop.Setup<string>("flowosCrop.apply", _ => true).SetResult("Y3JvcHBlZA==");
        _client.Page = MakePage(_pageId, "about", "About Us", "Draft");
        _client.UploadedOgImageUrl = "/media/t.freshupload.xyz";
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("About Us", cut.Markup));

        cut.FindComponent<InputFile>()
            .UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], "og.jpg", contentType: "image/jpeg"));

        // D52-X33 (#11406): the share image goes through the same crop screen as every photo; the bytes that travel are the crop's.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fu-crop-acts .fu-trigger")));
        cut.Find(".fu-crop-acts .fu-trigger").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.UploadOgImageCalled);
            Assert.Equal("/media/t.freshupload.xyz", cut.Find("input[name='content-og-image']").GetAttribute("value"));
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Admin"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<EditContentPage>(pb => pb.Add(c => c.Id, _pageId)));
    }

    // #13784 — a block stores the bare key (the public page adds /media/), and the picker offered nothing for it.
    [Fact]
    public void AnImageBlockHoldingABareKey_IsOfferedAsTheShareImage()
    {
        const string key = "u.deadbeefdeadbeefdeadbeefdeadbeef.cafef00dcafef00dcafef00dcafef00d";

        Assert.Equal("/media/" + key, FlowOS.Web.Media.ContentImageUrl.Of(key));
        Assert.Equal("/media/" + key, FlowOS.Web.Media.ContentImageUrl.Of("/media/" + key));
        Assert.Null(FlowOS.Web.Media.ContentImageUrl.Of("https://example.test/a.png"));

        _client.Page = MakePageWithImageBlock(_pageId, "about", "About Us", key);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal("/media/" + key, cut.Find(".ogp-thumb img").GetAttribute("src")));
    }

    private static ContentPageDto MakePage(Guid id, string slug, string title, string status) => new(
        id, slug, title, [], null, null, null, status, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

    private static ContentPageDto MakePageWithImageBlock(Guid id, string slug, string title, string imageMediaRef)
    {
        var block = new ContentBlockDto(
            Guid.NewGuid(), 1, "Image", null, null, null, null, null, null, null, null,
            imageMediaRef, "alt", null, null);
        return new ContentPageDto(
            id, slug, title, [block], null, null, null, "Draft", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
    }

    private sealed class FakeContentAdminClient : IContentAdminClient
    {
        public ContentPageDto? Page { get; set; }
        public bool PublishCalled { get; private set; }
        public bool UnpublishCalled { get; private set; }
        public bool ArchiveCalled { get; private set; }

        public Task<IReadOnlyList<ContentPageListItemDto>> GetAllPagesAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult<IReadOnlyList<ContentPageListItemDto>>([]);


        public Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(TenantId tenantId, ContentPageStatus? status, int page, int pageSize, CancellationToken ct)
            => throw new NotSupportedException();

        // #10732 — the first N reads fail, so the error state and its retry can be tested.
        public int FailingReads { get; set; }

        public Task<ContentPageDto?> GetPageAsync(TenantId tenantId, Guid id, CancellationToken ct)
        {
            if (FailingReads > 0)
            {
                FailingReads--;
                throw new InvalidOperationException("read failed");
            }

            return Task.FromResult(Page);
        }

        public Task<ContentPageDto> CreatePageAsync(TenantId tenantId, string slug, string title, string body, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> CreatePageWithBlocksAsync(TenantId tenantId, string slug, string title, IReadOnlyList<ContentBlockRequest> blocks, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> UpdatePageAsync(TenantId tenantId, Guid id, string title, string body, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> UpdatePageWithBlocksAsync(TenantId tenantId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken ct)
        {
            Page = Page! with { Title = title, OgImageUrl = ogImageUrl };
            return Task.FromResult(Page);
        }

        public string UploadedOgImageUrl { get; set; } = "/media/t.uploaded.ref";
        public bool UploadOgImageCalled { get; private set; }

        public Task<string> UploadOgImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken ct)
        {
            UploadOgImageCalled = true;
            return Task.FromResult(UploadedOgImageUrl);
        }

        public Task<ContentPageDto> ChangeSlugAsync(TenantId tenantId, Guid id, string slug, CancellationToken ct)
        {
            Page = Page! with { Slug = slug };
            return Task.FromResult(Page);
        }

        public Task<ContentPageDto> PublishAsync(TenantId tenantId, Guid id, CancellationToken ct)
        {
            PublishCalled = true;
            Page = Page! with { Status = "Published" };
            return Task.FromResult(Page);
        }

        public Task<ContentPageDto> UnpublishAsync(TenantId tenantId, Guid id, CancellationToken ct)
        {
            UnpublishCalled = true;
            Page = Page! with { Status = "Draft" };
            return Task.FromResult(Page);
        }

        public Task<ContentPageDto> ArchiveAsync(TenantId tenantId, Guid id, CancellationToken ct)
        {
            ArchiveCalled = true;
            Page = Page! with { Status = "Archived" };
            return Task.FromResult(Page);
        }
    }
}

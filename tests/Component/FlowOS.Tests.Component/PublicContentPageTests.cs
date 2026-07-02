using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.ContentHub;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class PublicContentPageTests : FlowOSTestContext
{
    private readonly FakePublicContentClient _client = new();

    public PublicContentPageTests()
    {
        Services.AddSingleton<IPublicContentClient>(_client);
    }

    [Fact]
    public void Renders_Title_And_Body_For_Published_Page()
    {
        _client.Page = MakePage("about", "About Us", "## Our story");

        var cut = Render<PublicContentPage>(p => p
            .Add(c => c.TenantSlug, "studio1")
            .Add(c => c.Slug, "about"));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("About Us", cut.Markup);
            // RichText Markdown now renders to HTML (#1866) — the heading appears rendered, not as raw '##'.
            Assert.Contains("<h2>Our story</h2>", cut.Markup);
            Assert.DoesNotContain("## Our story", cut.Markup);
        });
    }

    [Fact]
    public void Renders_Not_Found_When_Page_Is_Null()
    {
        _client.Page = null;

        var cut = Render<PublicContentPage>(p => p
            .Add(c => c.TenantSlug, "studio1")
            .Add(c => c.Slug, "nonexistent"));

        cut.WaitForAssertion(() => Assert.Contains("Page not found", cut.Markup));
    }

    [Fact]
    public void Emits_Seo_Meta_Description_When_Present()
    {
        _client.Page = MakePage("about", "About Us", "Body", metaDescription: "Learn about us");
        JSInterop.Mode = JSRuntimeMode.Loose;

        // Render HeadOutlet alongside the component so <HeadContent> output is visible in markup
        var cut = Render(builder =>
        {
            builder.OpenComponent<HeadOutlet>(0);
            builder.CloseComponent();
            builder.OpenComponent<PublicContentPage>(1);
            builder.AddAttribute(2, nameof(PublicContentPage.TenantSlug), "studio1");
            builder.AddAttribute(3, nameof(PublicContentPage.Slug), "about");
            builder.CloseComponent();
        });

        cut.WaitForAssertion(() =>
        {
            var meta = cut.Find("meta[name='description']");
            Assert.Equal("Learn about us", meta.GetAttribute("content"));
        });
    }

    [Fact]
    public void Emits_Og_Image_Meta_When_Present()
    {
        _client.Page = MakePage("about", "About Us", "Body", ogImageUrl: "https://example.com/og.jpg");
        JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = Render(builder =>
        {
            builder.OpenComponent<HeadOutlet>(0);
            builder.CloseComponent();
            builder.OpenComponent<PublicContentPage>(1);
            builder.AddAttribute(2, nameof(PublicContentPage.TenantSlug), "studio1");
            builder.AddAttribute(3, nameof(PublicContentPage.Slug), "about");
            builder.CloseComponent();
        });

        cut.WaitForAssertion(() =>
        {
            var meta = cut.Find("meta[property='og:image']");
            Assert.Equal("https://example.com/og.jpg", meta.GetAttribute("content"));
        });
    }

    private static PublicContentPageDto MakePage(
        string slug, string title, string body,
        string? metaTitle = null, string? metaDescription = null, string? ogImageUrl = null)
        => new(slug, title,
            string.IsNullOrWhiteSpace(body)
                ? []
                : [new FlowOS.Modules.ContentHub.Application.Queries.ContentBlockDto(Guid.NewGuid(), 1, "RichText", null, null, body, null, null, null, null, null, null, null, null)],
            metaTitle, metaDescription, ogImageUrl, DateTimeOffset.UtcNow);

    private sealed class FakePublicContentClient : IPublicContentClient
    {
        public PublicContentPageDto? Page { get; set; }

        public Task<PublicContentPageDto?> GetPublishedPageBySlugAsync(
            string tenantSlug, string slug, CancellationToken cancellationToken)
            => Task.FromResult(Page);
    }
}

using System.Globalization;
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

        cut.WaitForAssertion(() =>
        {
            // Shared /error/404-style surface inside the public shell (#2227), not an ad-hoc message.
            var state = cut.Find(".pub-content-state");
            Assert.Equal("404", cut.Find(".pub-content-state-code").TextContent);
            Assert.Contains("Page not found", state.TextContent);
            Assert.Equal("/", cut.Find(".pub-content-state-link").GetAttribute("href"));
        });
    }

    [Fact]
    public void Shows_Loading_Skeleton_With_AriaBusy_Before_Fetch_Resolves()
    {
        _client.Gate = new TaskCompletionSource();

        var cut = Render<PublicContentPage>(p => p
            .Add(c => c.TenantSlug, "studio1")
            .Add(c => c.Slug, "about"));

        // Fetch is still pending → skeleton matching the final layout, marked aria-busy.
        var skeleton = cut.Find(".pub-content-skeleton");
        Assert.Equal("true", skeleton.GetAttribute("aria-busy"));
        Assert.NotEmpty(cut.FindAll(".pub-skel"));

        _client.Gate.SetResult();
    }

    [Fact]
    public void Shows_Branded_Error_Surface_When_Fetch_Throws()
    {
        _client.Throw = true;

        var cut = Render<PublicContentPage>(p => p
            .Add(c => c.TenantSlug, "studio1")
            .Add(c => c.Slug, "about"));

        cut.WaitForAssertion(() =>
        {
            var alert = cut.Find(".pub-content-state[role='alert']");
            Assert.Contains("Something went wrong", alert.TextContent);
            Assert.Equal("/", cut.Find(".pub-content-state-link").GetAttribute("href"));
        });
    }

    [Fact]
    public void Renders_Publish_Date_In_Culture_Order_Not_Hardcoded_US_Order()
    {
        // #3746 — ToString("MMMM d, yyyy") was hardcoded US-order: under uk culture it produced
        // "серпня 6, 2026" (Ukrainian month name, English day-month-year order). The fixed format
        // must follow CurrentCulture, matching the pattern LegalDocumentPage.razor already uses.
        _client.Page = MakePage("about", "About Us", "Body") with
        {
            PublishedAt = new DateTimeOffset(2026, 8, 6, 0, 0, 0, TimeSpan.Zero),
        };

        WithUkrainianCulture(() =>
        {
            var cut = Render<PublicContentPage>(p => p
                .Add(c => c.TenantSlug, "studio1")
                .Add(c => c.Slug, "about"));

            cut.WaitForAssertion(() =>
            {
                var time = cut.Find(".pub-content-date");
                Assert.Equal("6 серпня 2026", time.TextContent.Trim());
            });
        });
    }

    private static void WithUkrainianCulture(Action body)
    {
        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        var uk = new CultureInfo("uk");
        CultureInfo.CurrentCulture = uk;
        CultureInfo.CurrentUICulture = uk;
        try
        {
            body();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }
    }

    [Fact]
    public void Renders_Tenant_Name_Eyebrow_When_Present()
    {
        _client.Page = MakePage("about", "About Us", "Body") with { TenantName = "Zen Studio" };

        var cut = Render<PublicContentPage>(p => p
            .Add(c => c.TenantSlug, "studio1")
            .Add(c => c.Slug, "about"));

        cut.WaitForAssertion(() =>
        {
            var eyebrow = cut.Find(".pub-content-eyebrow");
            // #3720 — the eyebrow is now the page's back-link to its studio, prefixed «← ». It asserted
            // the bare name until then, when it was a <p>: a label, and this page's only route to the
            // studio whose page it is did not exist.
            Assert.Contains("Zen Studio", eyebrow.TextContent);
            Assert.StartsWith("←", eyebrow.TextContent.Trim(), StringComparison.Ordinal);
            Assert.Equal("/s/studio1", eyebrow.GetAttribute("href"));
        });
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

    // #3757 — this was the one og:*-complete public surface missing twitter:* entirely: a link shared
    // to Twitter/X degraded to a bare og:* fallback while every other public page carried a card.
    [Fact]
    public void Emits_Twitter_Meta_MirroringOgTitleAndDescription()
    {
        _client.Page = MakePage("about", "About Us", "Body", metaDescription: "Learn about us");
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
            Assert.Equal("summary", cut.Find("meta[name='twitter:card']").GetAttribute("content"));
            Assert.Equal("About Us", cut.Find("meta[name='twitter:title']").GetAttribute("content"));
            Assert.Equal("Learn about us", cut.Find("meta[name='twitter:description']").GetAttribute("content"));
        });
    }

    private static PublicContentPageDto MakePage(
        string slug, string title, string body,
        string? metaTitle = null, string? metaDescription = null, string? ogImageUrl = null)
        => new(slug, title,
            string.IsNullOrWhiteSpace(body)
                ? []
                : [new FlowOS.Modules.ContentHub.Application.Queries.ContentBlockDto(Guid.NewGuid(), 1, "RichText", null, null, body, null, null, null, null, null, null, null, null, null)],
            metaTitle, metaDescription, ogImageUrl, DateTimeOffset.UtcNow);

    private sealed class FakePublicContentClient : IPublicContentClient
    {
        public PublicContentPageDto? Page { get; set; }
        public bool Throw { get; set; }
        public TaskCompletionSource? Gate { get; set; }
        public IReadOnlyList<StudioContentPageLink> Links { get; set; } = [];

        public async Task<PublicContentPageDto?> GetPublishedPageBySlugAsync(
            string tenantSlug, string slug, CancellationToken cancellationToken)
        {
            if (Gate is not null) await Gate.Task;
            if (Throw) throw new InvalidOperationException("content lookup failed");
            return Page;
        }

        public Task<IReadOnlyList<StudioContentPageLink>> ListPublishedPagesAsync(
            string tenantSlug, CancellationToken cancellationToken)
            => Task.FromResult(Links);
    }
}

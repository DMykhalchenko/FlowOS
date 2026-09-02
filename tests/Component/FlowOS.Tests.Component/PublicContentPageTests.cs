using System.Globalization;
using System.Text.RegularExpressions;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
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
                // #4736 — the date carries its predicate. It rendered bare, and a visitor read it as
                // "today" and reported the page as six days stale; the date was right, the sentence
                // was missing. `ContentPage.Published` already existed in PublicResource, wired to
                // nothing — a resource that reads as proof the label is rendered somewhere.
                Assert.Equal("Опубліковано 6 серпня 2026", time.TextContent.Trim());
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

    // #4849 — the Share key must actually invoke the copy-link module, matching the practitioner
    // profile's own Share behaviour (#2450), not sit as a decoration with no handler wired.
    [Fact]
    public void ShareButton_InvokesTheShareModule_AndShowsCopiedFeedback()
    {
        _client.Page = MakePage("about", "About Us", "Body");
        var shareModule = JSInterop.SetupModule($"./js/share.js?v={FlowOS.Web.AssetVersion.Current}");
        shareModule.Setup<string>("shareOrCopy", _ => true).SetResult("copied");

        var cut = Render<PublicContentPage>(p => p
            .Add(c => c.TenantSlug, "studio1")
            .Add(c => c.Slug, "about"));

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pub-content-share")));
        cut.Find(".pub-content-share").Click();

        cut.WaitForAssertion(() => Assert.Contains("Copied", cut.Find(".pub-content-share").TextContent));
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

    // #4845 — MetaDescription blank, but the page has a RichText block: og:description/description
    // derive from an excerpt of that block, not from a repeat of the title.
    [Fact]
    public void Emits_DescriptionExcerpt_FromFirstRichTextBlock_WhenMetaDescriptionUnset()
    {
        _client.Page = MakePage("about", "About Us", "## A calm space\n\nWe teach vinyasa and restorative practice.");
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
            var expected = "A calm space We teach vinyasa and restorative practice.";
            Assert.Equal(expected, cut.Find("meta[name='description']").GetAttribute("content"));
            Assert.Equal(expected, cut.Find("meta[property='og:description']").GetAttribute("content"));
        });
    }

    // #4845 — no explicit OgImageUrl, but the page has an image block: og:image is the block's own
    // media ref, made absolute, never omitted.
    [Fact]
    public void Emits_OgImage_FromFirstImageBlock_WhenNoExplicitOgImageUrl()
    {
        _client.Page = MakePageWithImageBlock("about", "About Us", "p.abc.def");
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
            Assert.EndsWith("/media/p.abc.def", cut.Find("meta[property='og:image']").GetAttribute("content"), StringComparison.Ordinal));
    }

    // #4845 — neither an explicit image nor an image block: the card is never actually imageless, it
    // falls back to the platform's default share asset.
    [Fact]
    public void Emits_PlatformDefaultOgImage_WhenNothingDerivable()
    {
        _client.Page = MakePage("about", "About Us", "Body");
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
            Assert.EndsWith("/brand/og-default.png", cut.Find("meta[property='og:image']").GetAttribute("content"), StringComparison.Ordinal));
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

    // #4736 — «Зателефонувати» + «Написати в Instagram» rendered on PRODUCTION as one run-on word,
    // «ЗателефонуватиНаписати в Instagram». Two halves, and only the first is visible to bUnit:
    //
    //   1. Razor emits no whitespace between two anchors produced by successive @foreach iterations,
    //      so nothing but CSS parts them — asserted here on the markup.
    //   2. `.pub-content-cta` had NO RULE in this component's own stylesheet. Blazor scopes CSS per
    //      component; the class was borrowed from the platform sibling's sheet, and a borrowed class
    //      is an unstyled class, not an inherited one (#4663). bUnit has no layout engine and does
    //      not apply scoped CSS at all, so a markup assertion passes just as happily over the broken
    //      page — the committed stylesheet is the only place this half can be observed.
    [Fact]
    public void Renders_Adjacent_Cta_Blocks_As_Two_Anchors_The_Stylesheet_Can_Separate()
    {
        _client.Page = MakePage("pershyi-vizyt", "Перший візит", string.Empty) with
        {
            Blocks =
            [
                MakeCta(1, "Зателефонувати", "tel:+380000000000"),
                MakeCta(2, "Написати в Instagram", "https://www.instagram.com/syntez.yoga"),
            ],
        };

        var cut = Render<PublicContentPage>(p => p
            .Add(c => c.TenantSlug, "syntez")
            .Add(c => c.Slug, "pershyi-vizyt"));

        cut.WaitForAssertion(() =>
        {
            var ctas = cut.FindAll(".pub-content-cta");
            Assert.Equal(2, ctas.Count);
            Assert.Equal("Зателефонувати", ctas[0].TextContent.Trim());
            Assert.Equal("Написати в Instagram", ctas[1].TextContent.Trim());
        });
    }

    [Fact]
    public void PublicContentPage_Stylesheet_Styles_Its_Own_Cta_Class()
    {
        var rule = ExtractRuleBlock(ReadScopedCss(), ".pub-content-cta");

        // The HORIZONTAL margin is the separator — not a glyph between the two labels, and not a
        // rule borrowed from a sibling component's sheet, which is exactly what was missing. A bare
        // `Assert.Contains("margin:")` would pass on `margin: 0.75rem 0 0 0`, which renders the two
        // CTAs flush against each other again: the production symptom, in two touching green boxes.
        // The second value of the shorthand must carry a UNIT — `0` does not, so `margin: 0.75rem 0 0 0`
        // fails here while `margin: 0.75rem 0.75rem 0 0` passes. That is the whole discrimination.
        Assert.Matches(@"margin:\s*[\d.]+\w+\s+[\d.]+(rem|px|em)", rule);
        Assert.Matches(@"display:\s*inline-flex", rule);
    }

    private static ContentBlockDto MakeCta(int order, string label, string url)
        => new(Guid.NewGuid(), order, "Cta", null, null, null, label, url, null, null, null, null, null, null, null);

    private static string ReadScopedCss()
    {
        var path = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components",
            "Pages", "Public", "PublicContentPage.razor.css");
        Assert.True(File.Exists(path), $"scoped stylesheet not found at {path}");
        return File.ReadAllText(path);
    }

    private static string ExtractRuleBlock(string css, string selector)
    {
        // Anchor on the selector at the start of a rule so `.pub-content-cta` does not match
        // `.pub-content-cta:focus-visible` or a descendant selector ending in the same class.
        var match = Regex.Match(css, @"(?<![\w.\-\]])" + Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(match.Success, $"CSS rule '{selector}' not found in PublicContentPage.razor.css");
        return match.Groups["body"].Value;
    }

    private static string FindRepoRoot()
    {
        // REPO_ROOT first: under the CI container's --artifacts-path the test binaries live outside
        // the source tree, so walking up from BaseDirectory cannot find FlowOS.sln (#918).
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("FlowOS.sln not found walking up from " + AppContext.BaseDirectory);
    }

    // Builds the DTO the way production `PublicContentPageDto.From` does — via SeoMetadata.Effective
    // over the page's own blocks — so a test fixture cannot drift from what the real derivation emits.
    private static PublicContentPageDto MakePage(
        string slug, string title, string body,
        string? metaTitle = null, string? metaDescription = null, string? ogImageUrl = null)
    {
        var blocks = string.IsNullOrWhiteSpace(body)
            ? new List<ContentBlockDto>()
            : new List<ContentBlockDto> { new(Guid.NewGuid(), 1, "RichText", null, null, body, null, null, null, null, null, null, null, null, null) };

        var seo = SeoMetadata.Create(metaTitle, metaDescription, ogImageUrl).Effective(
            title,
            blocks.FirstOrDefault(b => b.BlockType == "RichText")?.Markdown,
            blocks.FirstOrDefault(b => b.BlockType == "Image")?.ImageMediaRef);

        return new(slug, title, blocks, seo.Title, seo.Description, seo.OgImageUrl, seo.OgImageMediaRef, DateTimeOffset.UtcNow);
    }

    private static PublicContentPageDto MakePageWithImageBlock(string slug, string title, string imageMediaRef)
    {
        var blocks = new List<ContentBlockDto>
        {
            new(Guid.NewGuid(), 1, "Image", null, null, null, null, null, null, null, null, imageMediaRef, "A photo", null, null),
        };

        var seo = SeoMetadata.Empty.Effective(title, null, imageMediaRef);

        return new(slug, title, blocks, seo.Title, seo.Description, seo.OgImageUrl, seo.OgImageMediaRef, DateTimeOffset.UtcNow);
    }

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

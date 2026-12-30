using FlowOS.Web.Components.Shared;
using FlowOS.Web.ContentHub;
using Xunit;

namespace FlowOS.Tests.Component;

// #2270/#4845 — this preview calls the SAME SeoMetadata.Effective the public routes call, so it cannot
// diverge from what a public page would actually render.
public sealed class SeoPreviewCardTests : FlowOSTestContext
{
    [Fact]
    public void UsesMetaFields_WhenSet()
    {
        var cut = Render<SeoPreviewCard>(p => p
            .Add(c => c.Title, "About us")
            .Add(c => c.MetaTitle, "About Sunrise Yoga Studio")
            .Add(c => c.MetaDescription, "A calm space for practice.")
            .Add(c => c.Slug, "about-us")
            .Add(c => c.Host, "flowos.app"));

        Assert.Equal("About Sunrise Yoga Studio", cut.Find(".seopv-serp-title").TextContent.Trim());
        Assert.Equal("A calm space for practice.", cut.Find(".seopv-serp-desc").TextContent.Trim());
        Assert.Equal("About Sunrise Yoga Studio", cut.Find(".seopv-og-title").TextContent.Trim());
        Assert.Equal("A calm space for practice.", cut.Find(".seopv-og-desc").TextContent.Trim());
    }

    [Fact]
    public void FallsBackToTitle_WhenUnset_AndPageHasNoTextBlock()
    {
        var cut = Render<SeoPreviewCard>(p => p
            .Add(c => c.Title, "About us")
            .Add(c => c.Slug, "about-us")
            .Add(c => c.Host, "flowos.app"));

        Assert.Equal("About us", cut.Find(".seopv-serp-title").TextContent.Trim());
        Assert.Equal("About us", cut.Find(".seopv-serp-desc").TextContent.Trim());
        Assert.Equal("About us", cut.Find(".seopv-og-title").TextContent.Trim());
        Assert.Equal("About us", cut.Find(".seopv-og-desc").TextContent.Trim());
    }

    // #4845 — MetaDescription blank, but the page has a RichText block: the description is now an
    // excerpt of that block, not a repeat of the title.
    [Fact]
    public void DerivesDescription_FromFirstRichTextBlock_WhenMetaDescriptionUnset()
    {
        var cut = Render<SeoPreviewCard>(p => p
            .Add(c => c.Title, "About us")
            .Add(c => c.Slug, "about-us")
            .Add(c => c.Blocks, new List<ContentBlockEditorItem>
            {
                new() { BlockType = "RichText", Markdown = "## A calm space\n\nWe teach vinyasa and restorative practice." },
            }));

        Assert.Equal("A calm space We teach vinyasa and restorative practice.", cut.Find(".seopv-serp-desc").TextContent.Trim());
    }

    // #13881 — the preview makes the same choice as the public page: by Order, and an empty text block is passed over.
    [Fact]
    public void DerivesDescription_FromTheFirstTextByOrder_PassingOverAnEmptyBlock()
    {
        var cut = Render<SeoPreviewCard>(p => p
            .Add(c => c.Title, "Prices")
            .Add(c => c.Slug, "prices")
            .Add(c => c.Blocks, new List<ContentBlockEditorItem>
            {
                new() { BlockType = "RichText", Order = 3, Markdown = "Memberships for a month." },
                new() { BlockType = "RichText", Order = 1, Markdown = "" },
                new() { BlockType = "RichText", Order = 2, Markdown = "A trial class costs 300." },
            }));

        Assert.Equal("A trial class costs 300.", cut.Find(".seopv-serp-desc").TextContent.Trim());
    }

    [Fact]
    public void ShowsRealImage_WhenOgImageUrlSet()
    {
        var cut = Render<SeoPreviewCard>(p => p
            .Add(c => c.Title, "About us")
            .Add(c => c.OgImageUrl, "https://cdn.example/photo.jpg")
            .Add(c => c.Slug, "about-us"));

        var img = cut.Find(".seopv-og-img");
        Assert.Equal("https://cdn.example/photo.jpg", img.GetAttribute("src"));
    }

    // #4845 — no explicit OgImageUrl, but the page has an image block: that block's media ref stands
    // in, exactly as a public route's og:image would.
    [Fact]
    public void ShowsFirstBlockImage_WhenNoExplicitOgImageUrl()
    {
        var cut = Render<SeoPreviewCard>(p => p
            .Add(c => c.Title, "About us")
            .Add(c => c.Slug, "about-us")
            .Add(c => c.Blocks, new List<ContentBlockEditorItem>
            {
                new() { BlockType = "Image", ImageMediaRef = "p.abc.def" },
            }));

        var img = cut.Find(".seopv-og-img");
        Assert.Equal("/media/p.abc.def", img.GetAttribute("src"));
    }

    // #4845 — neither an explicit image nor an image block: the card is never actually imageless, it
    // falls back to the platform's default share asset instead of an empty-state placeholder.
    [Fact]
    public void ShowsPlatformDefaultImage_WhenNothingDerivable()
    {
        var cut = Render<SeoPreviewCard>(p => p
            .Add(c => c.Title, "About us")
            .Add(c => c.Slug, "about-us"));

        var img = cut.Find(".seopv-og-img");
        Assert.Equal("/brand/og-default.png", img.GetAttribute("src"));
    }

    [Fact]
    public void RendersSlug_AndHost_InTheSearchResultUrlLine()
    {
        var cut = Render<SeoPreviewCard>(p => p
            .Add(c => c.Title, "About us")
            .Add(c => c.Slug, "about-us")
            .Add(c => c.Host, "flowos.app"));

        var url = cut.Find(".seopv-serp-url");
        Assert.Contains("flowos.app", url.TextContent);
        Assert.Contains("about-us", url.TextContent);
    }

    [Fact]
    public void ShowsPlaceholder_WhenPathSegmentNotSet()
    {
        var cut = Render<SeoPreviewCard>(p => p
            .Add(c => c.Title, "About us")
            .Add(c => c.Slug, "about-us")
            .Add(c => c.Host, "flowos.app"));

        Assert.Single(cut.FindAll(".seopv-placeholder"));
    }

    // #4848 — an actor-owned route (e.g. the practitioner content editor) has its own real slug,
    // so it should show that instead of the "tenant slug not available" placeholder.
    [Fact]
    public void ShowsRealPathSegment_InPlaceOfPlaceholder_WhenSet()
    {
        var cut = Render<SeoPreviewCard>(p => p
            .Add(c => c.Title, "About us")
            .Add(c => c.Slug, "about-us")
            .Add(c => c.Host, "flowos.app")
            .Add(c => c.PathSegment, "jane-doe"));

        Assert.Empty(cut.FindAll(".seopv-placeholder"));
        Assert.Contains("jane-doe", cut.Find(".seopv-serp-url").TextContent);
    }

    // #6289 — the placeholder's meaning lived in a title=, invisible on touch. The token names itself.
    [Fact]
    public void Placeholder_NamesItselfInText_NotInATitle()
    {
        var cut = Render<SeoPreviewCard>(p => p
            .Add(c => c.Title, "About us")
            .Add(c => c.Slug, "about-us")
            .Add(c => c.Host, "flowos.app"));

        var placeholder = cut.Find(".seopv-placeholder");
        Assert.Null(placeholder.GetAttribute("title"));
        Assert.Contains("slug", placeholder.TextContent, StringComparison.OrdinalIgnoreCase);
    }
}

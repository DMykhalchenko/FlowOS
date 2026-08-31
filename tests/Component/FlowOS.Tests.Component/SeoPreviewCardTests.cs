using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #2270 — the fallback logic here must mirror PublicContentPage.razor's own HeadContent exactly
// (MetaTitle/MetaDescription fall back to Title, NOT a rich-text excerpt) so the preview never shows
// something the public page wouldn't actually render.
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

    // Verified against PublicContentPage.razor: `Page.MetaDescription ?? Page.Title` — Title, not an
    // excerpt of the page's RichText blocks.
    [Fact]
    public void FallsBackToTitle_ForBothMetaTitleAndMetaDescription_WhenUnset()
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

    [Fact]
    public void ShowsRealImage_WhenOgImageUrlSet()
    {
        var cut = Render<SeoPreviewCard>(p => p
            .Add(c => c.Title, "About us")
            .Add(c => c.OgImageUrl, "https://cdn.example/photo.jpg")
            .Add(c => c.Slug, "about-us"));

        var img = cut.Find(".seopv-og-img");
        Assert.Equal("https://cdn.example/photo.jpg", img.GetAttribute("src"));
        Assert.Empty(cut.FindAll(".seopv-og-img--empty"));
    }

    [Fact]
    public void ShowsEmptyStatePlaceholder_WhenOgImageUrlUnset()
    {
        var cut = Render<SeoPreviewCard>(p => p
            .Add(c => c.Title, "About us")
            .Add(c => c.Slug, "about-us"));

        Assert.Single(cut.FindAll(".seopv-og-img--empty"));
        Assert.Empty(cut.FindAll("img.seopv-og-img"));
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
}

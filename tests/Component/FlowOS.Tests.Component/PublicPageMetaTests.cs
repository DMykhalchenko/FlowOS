using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.SEO;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #8554 — a public page with no image of its own must still ship a canonical and a share card. The
// canonical drops the query so an ad landing with utm_* parameters is one URL to a crawler.
public sealed class PublicPageMetaTests : FlowOSTestContext
{
    [Fact]
    public void EmitsCanonicalWithoutQuery_AndTheDefaultShareCard()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.GetRequiredService<NavigationManager>().NavigateTo("/pricing?utm_source=ads#plans");

        var cut = RenderMeta("Тарифи — FlowOS", "Опис тарифів");

        cut.WaitForAssertion(() =>
        {
            var canonical = cut.Find("link[rel='canonical']").GetAttribute("href");
            Assert.EndsWith("/pricing", canonical);
            Assert.StartsWith("http", canonical);
            Assert.Equal(canonical, cut.Find("meta[property='og:url']").GetAttribute("content"));
            Assert.EndsWith(SocialImage.DefaultPath, cut.Find("meta[property='og:image']").GetAttribute("content"));
            Assert.Equal("summary_large_image", cut.Find("meta[name='twitter:card']").GetAttribute("content"));
            Assert.Equal("Опис тарифів", cut.Find("meta[name='description']").GetAttribute("content"));
        });
    }

    // #13859 — home, then this page.
    [Fact]
    public void APageThatNamesItsBreadcrumb_GetsTheMarkup()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.GetRequiredService<NavigationManager>().NavigateTo("/pricing?utm_source=ads");

        var with = RenderMeta("Тарифи — FlowOS", "Опис", "Тарифи");
        with.WaitForAssertion(() =>
        {
            var json = System.Text.Json.JsonElement.Parse(with.Find("script[type='application/ld+json']").TextContent);
            Assert.Equal("BreadcrumbList", json.GetProperty("@type").GetString());
            var steps = json.GetProperty("itemListElement").EnumerateArray().ToList();
            Assert.Equal(2, steps.Count);
            Assert.Equal("Тарифи", steps[1].GetProperty("name").GetString());
            Assert.Equal(with.Find("link[rel='canonical']").GetAttribute("href"), steps[1].GetProperty("item").GetString());
        });
    }

    [Fact]
    public void APageThatNamesNoBreadcrumb_GetsNoMarkup()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;

        var without = RenderMeta("Контакти — FlowOS", "Опис");
        without.WaitForAssertion(() => Assert.NotNull(without.Find("link[rel='canonical']")));
        Assert.Empty(without.FindAll("script[type='application/ld+json']"));
    }

    private IRenderedComponent<IComponent> RenderMeta(string title, string description, string? breadcrumb = null) =>
        Render(builder =>
        {
            builder.OpenComponent<HeadOutlet>(0);
            builder.CloseComponent();
            builder.OpenComponent<PublicPageMeta>(1);
            builder.AddComponentParameter(2, nameof(PublicPageMeta.Title), title);
            builder.AddComponentParameter(3, nameof(PublicPageMeta.Description), description);
            builder.AddComponentParameter(4, nameof(PublicPageMeta.BreadcrumbName), breadcrumb);
            builder.CloseComponent();
        });
}

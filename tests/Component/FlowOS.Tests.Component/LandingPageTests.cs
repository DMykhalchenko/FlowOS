using FlowOS.Web.Components.Pages;

namespace FlowOS.Tests.Component;

public sealed class LandingPageTests : FlowOSTestContext
{
    [Fact]
    public void Renders_Single_H1_With_Hero_Triptych()
    {
        var cut = Render<Home>();

        var h1 = cut.FindAll("h1");
        Assert.Single(h1);
        Assert.Contains("Your space.", h1[0].TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Exposes_Register_And_SignIn_Ctas_Without_Dead_Ends()
    {
        var cut = Render<Home>();

        var hrefs = cut.FindAll("a[href]")
            .Select(a => a.GetAttribute("href"))
            .ToList();

        // #2655 — the register CTA used to link to /account/register, whose only job is an
        // OnInitialized-time Nav.NavigateTo redirect to /account/sign-in?mode=register. On this
        // static-SSR page that redirect is a real HTTP round trip — a genuine full-page reload on
        // every click of the app's highest-traffic CTA. The landing page now links straight to the
        // destination instead; /account/register itself stays as a compat redirect, just no longer
        // has a caller from this page.
        Assert.Contains("/account/sign-in?mode=register", hrefs);
        Assert.Contains("/account/sign-in", hrefs);
        Assert.DoesNotContain("/account/register", hrefs);
        Assert.DoesNotContain(hrefs, h => string.IsNullOrWhiteSpace(h) || h == "#");
    }

    [Fact]
    public void Renders_FlowWordmark_Logo_NotKanjiSeal()
    {
        var cut = Render<Home>();

        Assert.DoesNotContain("忍", cut.Markup);                 // #1042: kanji seal removed
        var marks = cut.FindAll("svg.flow-wordmark");
        Assert.NotEmpty(marks);
        Assert.All(marks, m => Assert.Equal("FlowOS", m.GetAttribute("aria-label")));
    }

    // #4384 — twitter:card=summary_large_image REQUIRES an og:image/twitter:image pair; declaring it
    // with neither produced a broken/image-less preview on share. No default social-share asset exists
    // in wwwroot yet, so this page follows the same conditional every other public page uses
    // (StudioPublicHomePage, StudioClassesPage, PractitionerPublicProfilePage, BookingPage): "summary"
    // when there is no image. If an image is ever added here, it must upgrade to summary_large_image
    // together with a real og:image/twitter:image pair — never one without the other.
    [Fact]
    public void TwitterCard_IsSummary_NotSummaryLargeImage_SinceNoImageTagExists()
    {
        // HeadContent renders outside the component's own tree — HeadOutlet must render alongside it
        // for cut.Find to see the emitted <meta> tags (mirrors PublicContentPageTests' own convention).
        JSInterop.Mode = JSRuntimeMode.Loose;

        var cut = Render(builder =>
        {
            builder.OpenComponent<Microsoft.AspNetCore.Components.Web.HeadOutlet>(0);
            builder.CloseComponent();
            builder.OpenComponent<Home>(1);
            builder.CloseComponent();
        });

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("summary", cut.Find("meta[name='twitter:card']").GetAttribute("content"));
            Assert.Empty(cut.FindAll("meta[property='og:image']"));
            Assert.Empty(cut.FindAll("meta[name='twitter:image']"));
        });
    }
}

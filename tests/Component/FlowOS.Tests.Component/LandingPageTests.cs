using FlowOS.Web.SEO;
using FlowOS.Web.Components.Pages;

namespace FlowOS.Tests.Component;

public sealed class LandingPageTests : FlowOSTestContext
{
    [Fact]
    public void Renders_Single_H1_With_The_Slogan()
    {
        var cut = Render<Home>();

        var h1 = cut.FindAll("h1");
        Assert.Single(h1);
        Assert.Equal("Your knowledge. Your people. Your Trust.", h1[0].TextContent.Trim());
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
        // #6670 — every registration door on the page carries an intent, the footer's included:
        // a bare door opens a screen that says nothing about what the CTA promised. #7526 — and none of them carries the retired `mode=register`.
        Assert.Contains("/account/sign-in?intent=teach", hrefs);
        Assert.DoesNotContain("/account/sign-in", hrefs);
        Assert.DoesNotContain(hrefs, h => h!.Contains("mode=register", StringComparison.Ordinal));
        Assert.All(
            hrefs.Where(h => h!.StartsWith("/account/sign-in", StringComparison.Ordinal)),
            h => Assert.Contains("intent=", h, StringComparison.Ordinal));
        // #6975 — the bare `/account/sign-in` CTA was the footer's; the footer is layout chrome now
        // (LandingLayoutTests.Footer_* cover it). Home's own register CTAs (intent-carrying) stay here.
        Assert.DoesNotContain("/account/register", hrefs);
        Assert.DoesNotContain(hrefs, h => string.IsNullOrWhiteSpace(h) || h == "#");
    }

    // #1042 — no kanji seal on the landing body. The FlowWordmark itself is layout chrome now
    // (header + footer brand); its presence + aria-label are asserted in LandingLayoutTests (#6975
    // moved the footer's wordmark out of Home, leaving the body with none to find).
    [Fact]
    public void DoesNotRenderAKanjiSeal()
    {
        var cut = Render<Home>();

        Assert.DoesNotContain("忍", cut.Markup);
    }

    // #4384 — twitter:card=summary_large_image REQUIRES an og:image/twitter:image pair; declaring it
    // with neither produced a broken/image-less preview on share. #4858 supplied the asset, so the
    // condition this test was written to hold until is MET, and the assertion is inverted rather than
    // deleted: what actually needs guarding never changed — the card type and the image pair move
    // TOGETHER, never one without the other. Both directions are a defect, so both are asserted here.
    [Fact]
    public void TwitterCard_IsSummaryLargeImage_AndTheImagePairIsPresent()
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
            Assert.Equal("summary_large_image", cut.Find("meta[name='twitter:card']").GetAttribute("content"));

            var ogImage = cut.Find("meta[property='og:image']").GetAttribute("content");
            var twitterImage = cut.Find("meta[name='twitter:image']").GetAttribute("content");

            // The pair must agree — two tags naming different images is a card whose preview depends on
            // which crawler read it.
            Assert.Equal(ogImage, twitterImage);
            Assert.EndsWith(SocialImage.DefaultPath, ogImage);

            // Absolute, not root-relative: a crawler cannot resolve "/brand/…". This is the half that
            // looks right in markup and fails only in production, so it is asserted rather than eyeballed.
            Assert.StartsWith("http", ogImage);
        });
    }
}

using FlowOS.Web.Components.Pages;

namespace FlowOS.Tests.Component;

public sealed class LandingPageTests : FlowOSTestContext
{
    [Fact]
    public void Renders_Single_H1_With_Practitioner_First_Positioning()
    {
        var cut = Render<Home>();

        var h1 = cut.FindAll("h1");
        Assert.Single(h1);
        Assert.Contains("Your name on it", h1[0].TextContent, StringComparison.Ordinal);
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
    public void Exposes_Language_Switcher_On_Public_Landing()
    {
        var cut = Render<Home>();

        Assert.Single(cut.FindAll("form.flow-lang-switch"));
        // OS-style switcher: one control shows the active language and cycles to the next (#1143, #1829).
        Assert.Single(cut.FindAll("button.flow-lang-cycle"));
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
}

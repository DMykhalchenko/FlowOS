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

        Assert.Contains("/account/register", hrefs);
        Assert.Contains("/account/sign-in", hrefs);
        Assert.DoesNotContain(hrefs, h => string.IsNullOrWhiteSpace(h) || h == "#");
    }

    [Fact]
    public void Exposes_Language_Switcher_On_Public_Landing()
    {
        var cut = Render<Home>();

        Assert.Single(cut.FindAll("form.flow-lang-switch"));
        // Both supported languages are selectable from the landing (#1143).
        Assert.Equal(2, cut.FindAll(".flow-lang-option").Count);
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

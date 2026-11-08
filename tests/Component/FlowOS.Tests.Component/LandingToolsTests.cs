using FlowOS.Web.Components.Pages;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #7688 layer 1/4 — «Можливості» (W20-05, boards LandingFeatures / LandingPhoneFeatures): 18 tools from ONE list with a
// readiness mark. The marks are the boards' (the boards drew seven; the owner took «Магазин», «Розмови», «Огляд і попит» off on 2026-11-08 once their pages shipped), and an unbuilt tool is a dashed plate
// carrying «незабаром», never a plain one.
public sealed class LandingToolsTests : FlowOSTestContext
{
    private static readonly string[] SoonNumbers = ["9", "14", "17", "18"];

    [Fact]
    public void TheSection_ListsEighteenTools_InTheBoardsOrder()
    {
        var cut = Render<LandingTools>();

        var tools = cut.FindAll(".lt-tool");

        Assert.Equal(18, tools.Count);
        Assert.Equal(Enumerable.Range(1, 18).Select(n => Localizer($"Home.Tool{n}Name")), tools.Select(t => t.QuerySelector(".lt-name")!.TextContent));
    }

    [Fact]
    public void ExactlyTheFourUnbuiltTools_AreMarkedSoon_AndOnlyThose()
    {
        var cut = Render<LandingTools>();

        var soon = cut.FindAll(".lt-tool--soon");

        Assert.Equal(SoonNumbers.Select(n => Localizer($"Home.Tool{n}Name")), soon.Select(t => t.QuerySelector(".lt-name")!.TextContent));
        Assert.All(soon, t => Assert.Single(t.QuerySelectorAll(".lt-soon")));
        Assert.Equal(4, cut.FindAll(".lt-soon").Count);
    }

    [Fact]
    public void ThePhoneBoardShowsFourteen_TheRestAreMarkedWideOnly()
    {
        var cut = Render<LandingTools>();

        var wideOnly = cut.FindAll(".lt-tool--wide-only");

        Assert.Equal(18 - LandingToolCatalogue.PhoneVisible, wideOnly.Count);
        Assert.Equal(["15", "16", "17", "18"], wideOnly.Select(t => t.QuerySelector(".lt-name")!.TextContent).Select(NumberOf));
    }

    [Fact]
    public void EveryTool_HasANameAndALine_ThatAreNotTheirOwnKeys()
    {
        var cut = Render<LandingTools>();

        Assert.All(cut.FindAll(".lt-tool"), t =>
        {
            Assert.DoesNotContain("Home.Tool", t.TextContent);
            Assert.False(string.IsNullOrWhiteSpace(t.QuerySelector(".lt-name")!.TextContent));
            Assert.False(string.IsNullOrWhiteSpace(t.QuerySelector(".lt-text")!.TextContent));
        });
    }

    [Fact]
    public void TheHome_CarriesTheSection_BeforeTheTrustBlock()
    {
        var cut = Render<Home>();

        var html = cut.Markup;

        Assert.Single(cut.FindAll("#lp-tools"));
        Assert.True(html.IndexOf("id=\"lp-tools\"", StringComparison.Ordinal) < html.IndexOf("id=\"lp-trust\"", StringComparison.Ordinal));
    }

    private string Localizer(string key) => Services.GetRequiredService<IStringLocalizer<PublicResource>>()[key].Value;

    private string NumberOf(string name) =>
        Enumerable.Range(1, 18).Single(n => Localizer($"Home.Tool{n}Name") == name).ToString();
}

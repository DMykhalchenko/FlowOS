using FlowOS.BuildingBlocks.Application.Releases;
using Bunit;
using FlowOS.Web.Components.Pages;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #7688 layer 1/4, then the boards of 14.11 (#10476) — «Можливості» (W20-05, boards LandingFeatures / LandingPhoneFeatures): the tools from ONE list with a
// readiness mark. The owner's rule: every change of the words comes out together with the production flag of its function, and until then the page shows the
// words of before. The tests run with every flag off (the production default of the dark ones) and with the ones that matter on.
public sealed class LandingToolsTests : FlowOSTestContext
{
    private static readonly ReleaseFlag[] AllTheToolsFlags =
    [
        ReleaseFlags.LeasingFindHall, ReleaseFlags.IntegrationsGoogleMeetLink, ReleaseFlags.SchedulingMinBookingsCancel,
        ReleaseFlags.IntegrationsAirAlarmSource, ReleaseFlags.ClassesCatalogue, ReleaseFlags.IntegrationsGoogleBusinessProfile,
    ];

    private readonly SwitchableGate _gate = new();

    public LandingToolsTests() => Services.AddSingleton<IReleaseFlagGate>(_gate);

    private IRenderedComponent<LandingTools> RenderWith(params ReleaseFlag[] on)
    {
        _gate.On = on;
        return Render<LandingTools>();
    }

    // One registration for the whole test: a test that renders the section twice with different flags changes what the gate answers, not what is registered.
    private sealed class SwitchableGate : IReleaseFlagGate
    {
        public ReleaseFlag[] On { get; set; } = [];

        public bool IsEnabled(ReleaseFlag flag) => On.Contains(flag);
    }

    private IEnumerable<string> Names(IRenderedComponent<LandingTools> cut) => cut.FindAll(".lt-tool").Select(t => t.QuerySelector(".lt-name")!.TextContent);

    private IEnumerable<string> Soon(IRenderedComponent<LandingTools> cut) => cut.FindAll(".lt-tool--soon").Select(t => t.QuerySelector(".lt-name")!.TextContent);

    [Fact]
    public void WithNoFlagOn_TheSectionHasTheEighteenOfBefore_InTheBoardsOrder()
    {
        var cut = RenderWith();

        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18 }.Select(n => Localizer($"Home.Tool{n}Name")), Names(cut));
    }

    [Fact]
    public void WithEveryFlagOn_TheTwoNewTilesAppear_WhereTheBoardsPutThem()
    {
        var cut = RenderWith(AllTheToolsFlags);

        // «Автоскасування» after «Черга й місця»; «Підключення» after «Сторінка й віджет» (LandingFeatures).
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 19, 8, 9, 10, 20, 11, 12, 13, 14, 15, 16, 17, 18 }.Select(n => Localizer($"Home.Tool{n}Name")), Names(cut));
    }

    [Fact]
    public void ANewTile_IsNotAnnounced_UntilItsFunctionIsOn()
    {
        var onlyAutoCancel = RenderWith(ReleaseFlags.SchedulingMinBookingsCancel);

        Assert.Contains(Localizer("Home.Tool19Name"), Names(onlyAutoCancel));
        Assert.DoesNotContain(Localizer("Home.Tool20Name"), Names(onlyAutoCancel));
    }

    [Fact]
    public void TheAlarmTile_IsSoon_UntilTheAirAlarmSourceIsOn_AndTheShopIsSoonAlways()
    {
        var off = RenderWith();
        Assert.Equal([Localizer("Home.Tool9Name"), Localizer("Home.Tool13Name")], Soon(off));
        Assert.Equal(2, off.FindAll(".lt-soon").Count);

        var on = RenderWith(ReleaseFlags.IntegrationsAirAlarmSource);
        Assert.Equal([Localizer("Home.Tool13Name")], Soon(on));
        Assert.Single(on.FindAll(".lt-soon"));
    }

    // #11809: the public shop lists products and has no order action, so its plate is dashed and says «soon» in text; the legend about
    // dashed plates is drawn only while one is.
    [Fact]
    public void TheLegend_IsDrawnWhileAPlateIsDashed_AndTheShopPlateIsDashedWithTheWordSoon()
    {
        var cut = RenderWith();

        Assert.Single(cut.FindAll(".lt-legend"));
        var shop = cut.FindAll(".lt-tool").Single(t => t.QuerySelector(".lt-name")!.TextContent == Localizer("Home.Tool13Name"));
        Assert.Contains("lt-tool--soon", shop.ClassList);
        Assert.NotNull(shop.QuerySelector(".lt-soon"));
    }

    [Fact]
    public void TheSubstituteAccessAndStudentImportTiles_AreNoLongerSoon()
    {
        var cut = RenderWith();

        Assert.DoesNotContain(Localizer("Home.Tool14Name"), Soon(cut));
        Assert.DoesNotContain(Localizer("Home.Tool17Name"), Soon(cut));
        Assert.DoesNotContain(Localizer("Home.Tool18Name"), Soon(cut));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(10)]
    public void AFlaggedLine_ReadsAsBefore_UntilItsFunctionIsOn_AndAsTheBoardAfter(int tool)
    {
        var flag = LandingToolCatalogue.All.Single(t => t.Number == tool).TextWith!;
        string LineOf(IRenderedComponent<LandingTools> c) => c.FindAll(".lt-tool").Single(t => t.QuerySelector(".lt-name")!.TextContent == Localizer($"Home.Tool{tool}Name")).QuerySelector(".lt-text")!.TextContent;

        Assert.Equal(Localizer($"Home.Tool{tool}TextBefore"), LineOf(RenderWith()));
        Assert.Equal(Localizer($"Home.Tool{tool}Text"), LineOf(RenderWith(flag)));
        Assert.NotEqual(Localizer($"Home.Tool{tool}TextBefore"), Localizer($"Home.Tool{tool}Text"));
    }

    [Fact]
    public void ThePhoneBoardShowsFourteenOfTheTilesThatAreThere_TheRestAreMarkedWideOnly()
    {
        var cut = RenderWith(AllTheToolsFlags);

        var wideOnly = cut.FindAll(".lt-tool--wide-only");

        Assert.Equal(20 - LandingToolCatalogue.PhoneVisible, wideOnly.Count);
        Assert.Equal(Names(cut).Skip(LandingToolCatalogue.PhoneVisible), wideOnly.Select(t => t.QuerySelector(".lt-name")!.TextContent));
    }

    [Fact]
    public void EveryTool_HasANameAndALine_ThatAreNotTheirOwnKeys()
    {
        var cut = RenderWith(AllTheToolsFlags);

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

}

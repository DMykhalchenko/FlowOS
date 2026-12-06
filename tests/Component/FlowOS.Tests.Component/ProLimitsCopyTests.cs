using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Components.Pages;
using FlowOS.Web.Localization;
using FlowOS.Web.Pricing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X66 / DEC-433 (#12216, layer 12) — the public lines that said online payment or the embedded booking button need Pro read from a `.Limits` twin
// of their key while Release.Platform.ProLimits is on, and are the old lines otherwise.
public sealed class ProLimitsCopyTests : FlowOSTestContext
{
    private readonly Gate _gate = new();

    public ProLimitsCopyTests() => Services.AddSingleton<IReleaseFlagGate>(_gate);

    private sealed class Gate : IReleaseFlagGate
    {
        public bool LimitsOn { get; set; }

        public bool IsEnabled(ReleaseFlag flag) => LimitsOn && flag == ReleaseFlags.PlatformProLimits;
    }

    private IStringLocalizer<PublicResource> Public => Services.GetRequiredService<IStringLocalizer<PublicResource>>();

    [Fact]
    public void WithTheFlagOff_TheKeyItselfIsRead()
    {
        Assert.Equal(Public["Home.Trust3Text"].Value, ProLimitsCopy.Text(Public, _gate, "Home.Trust3Text"));
        Assert.Contains("with Pro", ProLimitsCopy.Text(Public, _gate, "Home.Trust3Text"));
    }

    [Fact]
    public void WithTheFlagOn_TheTwinIsRead_AndItNamesNoProRequirement()
    {
        _gate.LimitsOn = true;

        var text = ProLimitsCopy.Text(Public, _gate, "Home.Trust3Text");

        Assert.Equal(Public["Home.Trust3Text.Limits"].Value, text);
        Assert.DoesNotContain("with Pro", text);
    }

    [Fact]
    public void WithTheFlagOn_AKeyWithNoTwin_IsReadAsItIs()
    {
        _gate.LimitsOn = true;

        Assert.Equal(Public["Home.Trust1Text"].Value, ProLimitsCopy.Text(Public, _gate, "Home.Trust1Text"));
    }

    [Theory]
    [InlineData("Home.TeacherBlock6Text")]
    [InlineData("Home.SpaceBlock4Text")]
    [InlineData("Home.SpaceBlock6Text")]
    [InlineData("Home.SpaceBlock6TextBefore")]
    [InlineData("Home.Tool2Text")]
    [InlineData("Home.Tool10Text")]
    [InlineData("Home.Tool10TextBefore")]
    [InlineData("Home.Trust3Text")]
    [InlineData("Home.FaqA5")]
    public void EveryLine_HasATwin_ThatNoLongerSaysItNeedsPro(string key)
    {
        var twin = Public[key + ProLimitsCopy.Suffix];

        Assert.False(twin.ResourceNotFound);
        Assert.NotEqual(Public[key].Value, twin.Value);
        Assert.DoesNotContain("with Pro", twin.Value);
        Assert.DoesNotContain("opens online payment", twin.Value);
        Assert.DoesNotContain("available with Pro", twin.Value);
    }

    [Fact]
    public void TheLanding_WithTheFlagOn_ShowsTheTwinOfTheSpaceLine_AndNotTheOldOne()
    {
        _gate.LimitsOn = true;

        var markup = Render<Home>().Markup;

        Assert.Contains(System.Net.WebUtility.HtmlEncode(Public["Home.SpaceBlock4Text.Limits"].Value), markup);
        Assert.DoesNotContain(System.Net.WebUtility.HtmlEncode(Public["Home.SpaceBlock4Text"].Value), markup);
    }

    [Fact]
    public void TheLanding_WithTheFlagOff_StillShowsTheOldSpaceLine()
    {
        var markup = Render<Home>().Markup;

        Assert.Contains(System.Net.WebUtility.HtmlEncode(Public["Home.SpaceBlock4Text"].Value), markup);
    }
}

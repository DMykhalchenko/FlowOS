// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// #7376 (D17-K2, O3, O4) — the short sheet's body: one clarification on the time line (the countdown only under the threshold),
// and one fact row «platform · payment». The link is not an input at all — only the recognised platform.
public sealed class EventJoinStepTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 10, 19, 6, 0, 0, TimeSpan.Zero);

    private IRenderedComponent<EventJoinStep> Render(
        TimeSpan startsIn, TimeSpan? threshold = null, MeetingProvider? provider = MeetingProvider.GoogleMeet, string? payment = null, string modifier = "neutral") =>
        Render<EventJoinStep>(ps => ps
            .Add(p => p.Title, "Ранкова віньяса")
            .Add(p => p.Who, "Марія Бондар")
            .Add(p => p.Start, Now + startsIn)
            .Add(p => p.End, Now + startsIn + TimeSpan.FromHours(1))
            .Add(p => p.Now, Now)
            .Add(p => p.Provider, provider)
            .Add(p => p.PaymentLabel, payment)
            .Add(p => p.PaymentModifier, modifier)
            .Add(p => p.CountdownThreshold, threshold));

    [Fact]
    public void UnderTheThreshold_TheAsideIsTheCountdown_InMinutesRoundedUp()
    {
        var cut = Render(TimeSpan.FromMinutes(11.2));

        Assert.Equal("in 12 min", cut.Find(".shs-aside").TextContent);
    }

    [Fact]
    public void OverTheThreshold_TheAsideIsTheDay_NotACountdown()
    {
        var cut = Render(TimeSpan.FromMinutes(90));

        Assert.Equal("today", cut.Find(".shs-aside").TextContent);
    }

    [Fact]
    public void ThresholdZero_NeverShowsTheCountdown()
    {
        var cut = Render(TimeSpan.FromMinutes(5), threshold: TimeSpan.Zero);

        Assert.Equal("today", cut.Find(".shs-aside").TextContent);
    }

    [Fact]
    public void AClassUnderWay_SaysItIsInProgress()
    {
        var cut = Render(TimeSpan.FromMinutes(-10));

        Assert.NotEqual("today", cut.Find(".shs-aside").TextContent);
        Assert.DoesNotContain("min", cut.Find(".shs-aside").TextContent);
    }

    [Theory]
    [InlineData(MeetingProvider.Zoom, "Zoom")]
    [InlineData(MeetingProvider.GoogleMeet, "Google Meet")]
    [InlineData(MeetingProvider.Teams, "Microsoft Teams")]
    [InlineData(MeetingProvider.YouTube, "YouTube")]
    [InlineData(MeetingProvider.Other, "Online")]
    public void ThePlatformRow_NamesTheRecognisedPlatform_AndOtherReadsOnline(MeetingProvider provider, string expected) =>
        Assert.Equal(expected, Render(TimeSpan.FromHours(1), provider: provider).Find(".shs-label").TextContent);

    [Fact]
    public void NoProvider_ReadsOnline()
    {
        Assert.Equal("Online", Render(TimeSpan.FromHours(1), provider: null).Find(".shs-label").TextContent);
    }

    [Fact]
    public void ThePaymentValue_IsDrawnOnlyWhenThereIsOne_AndCarriesItsColourClass()
    {
        var withPayment = Render(TimeSpan.FromHours(1), payment: "Not paid", modifier: "awaiting");
        var without = Render(TimeSpan.FromHours(1));

        Assert.Equal("Not paid", withPayment.Find(".shs-value--awaiting").TextContent);
        Assert.Empty(without.FindAll(".shs-value"));
    }
}

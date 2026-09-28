// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #6500 — investigated as "picking a period value reads as the filter resetting". Live-verified
// (staging seed, Host facet, «Бронювання»): the mechanism already matches component-canon §6a-subview
// exactly — OnPeriodChanged fires with the picked value, the plate swaps back to the sub-view axis (BY
// DESIGN, not a defect), and the funnel key lights (`is-narrowed` + the 6px dot). No code defect was
// found; this locks the correct mechanism in as a regression guard so a future change cannot silently
// break the one thing #6500 asked someone to check by hand.
public sealed class FlowFeedToolbarTests : FlowOSTestContext
{
    private static readonly FeedSubViewTab[] BookingSubViews =
    [
        new("all", "Записи"),
        new("queue", "Черга"),
    ];

    // §6a-subview — a cell with sub-views shows the sub-view axis by default, not the period scope, and
    // the funnel key is present but unlit (Period defaults to All, so nothing is narrowed).
    [Fact]
    public void ACellWithSubViews_OpensOnTheSubViewAxis_WithAnUnlitPeriodKey()
    {
        var cut = Render<FlowFeedToolbar>(p => p
            .Add(x => x.Period, FeedPeriod.All)
            .Add(x => x.HasTimelineAxis, true)
            .Add(x => x.SubViews, BookingSubViews)
            .Add(x => x.ActiveSubView, "all"));

        Assert.NotEmpty(cut.FindAll(".ftb-views"));
        Assert.Empty(cut.FindAll(".ftb-period"));
        var key = cut.Find(".ftb-period-key");
        Assert.DoesNotContain("is-narrowed", key.ClassList);
    }

    // The exact repro in #6500's report: tap the funnel, pick a non-"All" period. OnPeriodChanged must
    // fire with the PICKED value — not lost, not reverted.
    [Fact]
    public async Task PickingAPeriod_InvokesOnPeriodChanged_WithThePickedValue()
    {
        FeedPeriod? picked = null;
        var cut = Render<FlowFeedToolbar>(p => p
            .Add(x => x.Period, FeedPeriod.All)
            .Add(x => x.HasTimelineAxis, true)
            .Add(x => x.SubViews, BookingSubViews)
            .Add(x => x.ActiveSubView, "all")
            .Add(x => x.OnPeriodChanged, EventCallback.Factory.Create<FeedPeriod>(this, v => picked = v)));

        await cut.Find(".ftb-period-key").ClickAsync(new());
        Assert.NotEmpty(cut.FindAll(".ftb-period"));

        // "Сьогодні" is FeedPeriod.Today (index 0) — the segment order IS the enum's order (FeedPeriod.cs).
        await cut.Find(".ftb-period .seg-item").ClickAsync(new());

        Assert.Equal(FeedPeriod.Today, picked);
    }

    // The swap-back to the sub-view axis is BY DESIGN (§6a-subview: "picking a period swaps the sub-view
    // axis back") — not the regression. What must survive it is the confirmation: once the parent hands
    // the narrowed Period back down, the funnel key is lit (`is-narrowed`), which is the one visible cue
    // #6500's own investigation named as the (correctly working, but easy-to-miss) signal.
    [Fact]
    public void AfterAPeriodIsPicked_ThePlateSwapsBackToTheSubViewAxis_WithTheKeyLit()
    {
        var cut = Render<FlowFeedToolbar>(p => p
            .Add(x => x.Period, FeedPeriod.Today)
            .Add(x => x.HasTimelineAxis, true)
            .Add(x => x.SubViews, BookingSubViews)
            .Add(x => x.ActiveSubView, "all"));

        Assert.NotEmpty(cut.FindAll(".ftb-views"));
        Assert.Empty(cut.FindAll(".ftb-period"));
        var key = cut.Find(".ftb-period-key");
        Assert.Contains("is-narrowed", key.ClassList);
    }
}

// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// #7352 (D14-P1…P3, D17-K3/K4) — the payment sheet: the deadline row only when a deadline exists, a muted way keeps its reason and cannot be picked.
public sealed class PayWaySheetTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = new(2026, 10, 17, 7, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<PayWaySheet.PayWay> Ways =
    [
        new(PayWaySheet.PayWayKey.Card, "Карткою", "450 ₴"),
        new(PayWaySheet.PayWayKey.OnSite, "На місці", "450 ₴"),
        new(PayWaySheet.PayWayKey.Membership, "Абонемент", "450 ₴", "не діє на майстер-класи"),
    ];

    private IRenderedComponent<PayWaySheet> Render(string? payBy, Action<PayWaySheet.PayWayKey>? picked = null) =>
        Render<PayWaySheet>(ps => ps
            .Add(p => p.Title, "Майстер-клас: стійки")
            .Add(p => p.Who, "Катерина Л.")
            .Add(p => p.Start, Start)
            .Add(p => p.End, Start.AddHours(2))
            .Add(p => p.Aside, "сб, 17 жовт.")
            .Add(p => p.PayByText, payBy)
            .Add(p => p.Ways, Ways)
            .Add(p => p.Selected, PayWaySheet.PayWayKey.Card)
            .Add(p => p.SelectedChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create<PayWaySheet.PayWayKey>(this, k => picked?.Invoke(k))));

    [Fact]
    public void WithADeadline_TheFactRowIsDrawnInTheAwaitingTone()
    {
        var value = Render("до пт").Find(".shs-value--awaiting");

        Assert.Equal("до пт", value.TextContent);
    }

    [Fact]
    public void WithoutADeadline_NoFactRowIsDrawn()
    {
        Assert.Empty(Render(null).FindAll(".shs-row"));
    }

    [Fact]
    public void AnUnavailableWay_ShowsItsReason_InPlaceOfTheSum_AndIsNotPickable()
    {
        var picks = new List<PayWaySheet.PayWayKey>();
        var cut = Render("до пт", picks.Add);
        var muted = cut.FindAll(".pw-way")[2];

        Assert.Equal("true", muted.GetAttribute("aria-disabled"));
        Assert.Equal("не діє на майстер-класи", muted.QuerySelector(".pw-reason")!.TextContent);
        Assert.Null(muted.QuerySelector(".pw-sum"));

        muted.Click();
        Assert.Empty(picks);

        cut.FindAll(".pw-way")[1].Click();
        Assert.Equal([PayWaySheet.PayWayKey.OnSite], picks);
    }
}

// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;
using FlowOS.Web.Shop;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #8757 (3/3) — «Абонементи» and «Замовлення» are drawn by the shared list row of the ListRow board, and ask for no move: the board's «Продовжити» and «Видати» need domain
// moves that do not exist yet (#7332, #7601, #7514), so a pill here would be a key that is refused.
public sealed class ListRowBoardRowTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Day = new(2026, 10, 27, 9, 0, 0, TimeSpan.Zero);

    private static MembershipFeedItem Membership(string? clientName, string? state) => new(
        new TenantMembershipView(Guid.NewGuid(), Guid.NewGuid(), "Тетяна Гнатюк", "Пакет 8", "Active", 2, Day.AddDays(-30), Day.AddDays(20)),
        "Тетяна Гнатюк · залишилось 2", FaceRef: null, ClientName: clientName, StateText: state);

    private static OrderFeedItem Order(string status) => new(
        new TenantOrderView(Guid.NewGuid(), Guid.NewGuid(), "Олена Коваль", status, 45_000, Day, []),
        "Хустина для медитації ×1", status, "Олена Коваль");

    [Fact]
    public void Membership_DrawsTheHolderAsTheName_AndThePlanAndItsStateAsTheDetail()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Membership("Тетяна Гнатюк", "залишилось 2")));

        Assert.Equal("Тетяна Гнатюк", cut.Find(".lr-name").TextContent.Trim());
        Assert.Equal("Пакет 8 · залишилось 2", cut.Find(".lr-detail").TextContent.Trim());
        Assert.Equal("Т", cut.Find(".lr-disc").TextContent.Trim());
        Assert.Empty(cut.FindAll(".fc-card"));
    }

    [Fact]
    public void Membership_BuiltWithoutTheSourcesWords_StaysOnTheOldCard()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Membership(null, null)));

        Assert.Empty(cut.FindAll(".lr"));
        Assert.NotEmpty(cut.FindAll(".fc-card"));
    }

    [Fact]
    public void Membership_AsksForNoMove_EvenWhereTheHostMayAct()
    {
        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, Membership("Тетяна Гнатюк", "залишилось 2"))
            .Add(c => c.OnAction, EventCallback.Factory.Create<FeedRowAction>(this, _ => { })));

        Assert.Empty(cut.FindAll(".lr-pill"));
        Assert.Empty(cut.FindAll(".lr-ring"));
    }

    [Theory]
    [InlineData("Confirmed")]
    [InlineData("Cancelled")]
    public void Order_DrawsTheClientAsTheName_WhatWasOrderedAndItsStateAsTheDetail_AndTheTotalAsTheFigure(string status)
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Order(status)));

        Assert.Equal("Олена Коваль", cut.Find(".lr-name").TextContent.Trim());
        Assert.Equal($"Хустина для медитації ×1 · {status}", cut.Find(".lr-detail").TextContent.Trim());
        Assert.Equal(AdminMoneyDisplay.Format(45_000), cut.Find(".lr-amount").TextContent.Trim());
        Assert.Empty(cut.FindAll(".lr-pill"));
    }
}

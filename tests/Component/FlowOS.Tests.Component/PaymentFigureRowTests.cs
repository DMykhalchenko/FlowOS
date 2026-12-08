// SPDX-License-Identifier: Apache-2.0
using Bunit;
using Microsoft.AspNetCore.Components;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using Xunit;

namespace FlowOS.Tests.Component;

// #6846, as moved onto the ListRow board by #8757 — the «Оплати» rows are FIGURE-focus: the payer is the name, the amount the figure, the class and the state the detail,
// and the initial still names the entity — never the price and never the status.
public sealed class PaymentFigureRowTests : FlowOSTestContext
{
    private static PaymentFeedItem Payment(string status, string description = "Хатха-йога", long kopecks = 120_000, string? studio = null, string? payer = null) =>
        new(new PaymentDto(
            Guid.NewGuid(), "order-1", Guid.Empty, kopecks, description, status, DateTimeOffset.UtcNow.AddHours(-2),
            null, null, null, payer, null, null, null, null, null, "Charge"), studio);

    [Fact]
    public void Payment_DrawsThePayerAsTheName_TheAmountAsTheFigure_AndTheClassAndStateAsTheDetail()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Payment("Pending", payer: "Ірина Мороз")));

        Assert.Equal("Ірина Мороз", cut.Find(".lr-name").TextContent.Trim());
        Assert.Equal(AdminMoneyDisplay.FormatCompact(120_000), cut.Find(".lr-amount").TextContent.Trim());
        Assert.StartsWith("Хатха-йога · ", cut.Find(".lr-detail").TextContent.Trim());
        Assert.Empty(cut.FindAll(".fc-card"));
    }

    [Fact]
    public void Payment_StatusIsAWordOnTheDetailLine_NeverTheName()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Payment("Pending", payer: "Ірина Мороз")));

        var status = ((IEventFeedItem)Payment("Pending")).StatusSuffix!;
        Assert.Contains(status, cut.Find(".lr-detail").TextContent);
        Assert.DoesNotContain(status, cut.Find(".lr-name").TextContent);
    }

    [Fact]
    public void Payment_WithNoPayerName_IsNamedByItsClass()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Payment("Completed")));

        Assert.Equal("Хатха-йога", cut.Find(".lr-name").TextContent.Trim());
    }

    [Fact]
    public void Payment_ATeachersRowNamesTheStudioOnTheDetailLine()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Payment("Completed", payer: "Ірина Мороз", studio: "Сакура")));

        Assert.EndsWith("· Сакура", cut.Find(".lr-detail").TextContent.Trim());
    }

    [Fact]
    public void Payment_OnlyARefundOwedRowAsksForAMove_AndOnlyWhereTheHostMayAct()
    {
        Assert.Null(((IEventFeedItem)Payment("Completed")).ListRow!.Action);
        Assert.Null(((IEventFeedItem)Payment("Pending")).ListRow!.Action);
        Assert.Equal(FeedRowAction.Refund, ((IEventFeedItem)Payment("RefundOwed")).ListRow!.Action);

        var readOnly = Render<FlowCard>(p => p.Add(c => c.Item, Payment("RefundOwed", payer: "Ірина Мороз")));
        Assert.Empty(readOnly.FindAll(".lr-pill"));
        Assert.Empty(readOnly.FindAll(".lr-ring"));

        FeedRowAction? taken = null;
        var acting = Render<FlowCard>(p => p
            .Add(c => c.Item, Payment("RefundOwed", payer: "Ірина Мороз"))
            .Add(c => c.OnAction, EventCallback.Factory.Create<FeedRowAction>(this, a => taken = a)));
        Assert.Equal("↩", acting.Find(".lr-ring").TextContent.Trim());
        acting.Find(".lr-pill").Click();
        Assert.Equal(FeedRowAction.Refund, taken);
    }

    [Fact]
    public void Debt_AsksForARemind_WithTheAmountStillOwedOnTheNameLine()
    {
        var debt = new DebtFeedItem(new HostDebtView(
            Guid.NewGuid(), "booking-1", Guid.NewGuid(), "Разовий візит", 90_000, 50_000, 40_000, new DateTimeOffset(2026, 10, 27, 9, 0, 0, TimeSpan.Zero), "Наталія Д.", HasSettlementInFlight: false));
        FeedRowAction? taken = null;

        var cut = Render<FlowCard>(p => p
            .Add(c => c.Item, debt)
            .Add(c => c.OnAction, EventCallback.Factory.Create<FeedRowAction>(this, a => taken = a)));

        Assert.Equal("₴", cut.Find(".lr-ring").TextContent.Trim());
        Assert.Equal("Наталія Д.", cut.Find(".lr-name").TextContent.Trim());
        Assert.Equal(AdminMoneyDisplay.Format(40_000), cut.Find(".lr-amount-inline").TextContent.Trim());
        // #12450, board ListRowLongName — on this line the name is the part that gives way; the sum stays whole.
        Assert.NotEmpty(cut.FindAll(".lr-name.lr-name--yields"));
        cut.Find(".lr-pill").Click();
        Assert.Equal(FeedRowAction.Remind, taken);
    }

    [Theory]
    [InlineData("Completed", FeedStatusTone.Positive)]
    [InlineData("Accepted", FeedStatusTone.Positive)]
    [InlineData("Expired", FeedStatusTone.Warning)]
    [InlineData("Failed", FeedStatusTone.Warning)]
    [InlineData("RefundOwed", FeedStatusTone.Warning)]
    [InlineData("Pending", FeedStatusTone.Neutral)]
    [InlineData("Refunded", FeedStatusTone.Neutral)]
    public void Payment_StatusToneFollowsWhatTheOperatorHasToDo(string status, FeedStatusTone tone) =>
        Assert.Equal(tone, ((IEventFeedItem)Payment(status)).StatusTone);

    [Fact]
    public void Payment_LetterNeverComesFromTheAmount()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Payment("Pending", description: "Разовий візит", kopecks: 555_00)));

        Assert.Equal("Р", cut.Find(".lr-disc").TextContent.Trim());
    }

    [Fact]
    public void Payment_ASingleStudioRowHasNoDetailLine_AndATeachersRowNamesTheStudio()
    {
        Assert.Null(((IEventFeedItem)Payment("Completed")).Location);
        Assert.Equal("Сакура", ((IEventFeedItem)Payment("Completed", studio: "Сакура")).Location);
    }

    [Fact]
    public void Payment_EyebrowIsRowData_SoAConstantClassTitleIsNeverCollapsed()
    {
        Assert.True(((IEventFeedItem)Payment("Completed")).EyebrowIsRowData);
    }

    [Fact]
    public void Debt_EssenceIsWhatIsStillOwed_AndAPartPaidOrderSaysItsTotalOnTheDetailLine()
    {
        var item = new DebtFeedItem(new HostDebtView(
            Guid.NewGuid(), "sub-1", Guid.NewGuid(), "Разовий візит",
            90_000, 50_000, 40_000, DateTimeOffset.UtcNow, "Клієнт", HasSettlementInFlight: false) with
        { StudioName = "Сакура" });
        var feed = (IEventFeedItem)item;

        Assert.Equal(AdminMoneyDisplay.Format(40_000), feed.Title);
        Assert.Equal(FeedStatusTone.Warning, feed.StatusTone);
        Assert.Contains(AdminMoneyDisplay.Format(90_000), feed.Location);
        Assert.EndsWith("· Сакура", feed.Location);
    }

    [Fact]
    public void Credit_DrawsTheOverpaidAmount_WithAWarningStatus()
    {
        var item = new CreditFeedItem(new HostCreditView(
            Guid.NewGuid(), "booking-1", Guid.NewGuid(), "Хатха-йога", 30_000, 50_000, -20_000, DateTimeOffset.UtcNow, "Daria Koval", null));
        var feed = (IEventFeedItem)item;

        Assert.Equal(AdminMoneyDisplay.Format(20_000), feed.Title);
        Assert.Equal(FeedStatusTone.Warning, feed.StatusTone);
        Assert.True(feed.EssenceIsFigure);
    }
}

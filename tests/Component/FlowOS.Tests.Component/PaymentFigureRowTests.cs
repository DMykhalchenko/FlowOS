// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using Xunit;

namespace FlowOS.Tests.Component;

// #6846 — the «Оплати» rows are FIGURE-focus: the amount is the essence line, the class title the eyebrow, the
// status a coloured mark above the time, and the accent letter still names the class — never the price.
public sealed class PaymentFigureRowTests : FlowOSTestContext
{
    private static PaymentFeedItem Payment(string status, string description = "Хатха-йога", long kopecks = 120_000, string? studio = null) =>
        new(new PaymentDto(
            Guid.NewGuid(), "order-1", Guid.Empty, kopecks, description, status, DateTimeOffset.UtcNow.AddHours(-2),
            null, null, null, null, null, null, null, null, null, "Charge"), studio);

    [Fact]
    public void Payment_DrawsTheAmountAsTheLargeEssence_AndTheClassTitleAsTheEyebrow()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Payment("Completed")));

        Assert.Equal(AdminMoneyDisplay.Format(120_000), cut.Find(".fc-title").TextContent.Trim());
        Assert.Contains("fc-title--figure", cut.Find(".fc-title").ClassName);
        Assert.Equal("Хатха-йога", cut.Find(".fc-studio").TextContent.Trim());
    }

    [Fact]
    public void Payment_StatusIsAColouredMarkAboveTheTime_NotTheEyebrow()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Payment("Completed")));

        var right = cut.Find(".fc-right");
        var status = right.QuerySelector(".fc-status-label")!;
        Assert.Contains("fc-status-label--positive", status.ClassName);
        Assert.True(right.InnerHtml.IndexOf("fc-status-label", StringComparison.Ordinal) < right.InnerHtml.IndexOf("fc-rtime", StringComparison.Ordinal));
        Assert.DoesNotContain(status.TextContent.Trim(), cut.Find(".fc-studio").TextContent);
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
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Payment("Completed", description: "Разовий візит", kopecks: 555_00)));

        Assert.Equal("Р", cut.Find(".fc-avatar text").TextContent);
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

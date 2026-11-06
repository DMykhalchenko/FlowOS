// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using Xunit;

namespace FlowOS.Tests.Component;

// #7354 (D15-S2, S4; boards Payments, DeskPayments) — the head of the space tab «Оплати» and the history rows under it.
public sealed class PaymentsWeekTests : FlowOSTestContext
{
    // A Wednesday, so Monday and Tuesday are behind it and Thursday on are ahead.
    private static readonly DateTimeOffset Wednesday = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset Utc(DateTimeOffset value) => value;

    private static PaymentDto Payment(string status, long kopecks, DateTimeOffset at, string? provider = null, string? method = null, string? payer = "Ірина Мороз") =>
        new(Guid.NewGuid(), "order-1", Guid.Empty, kopecks, "Мобільність", status, at,
            null, null, null, payer, null, method, null, null, null, "Charge", provider);

    [Fact]
    public void Week_SumsOnlyTheMoneyTheStudioKept_IntoTheDayOfEachPayment()
    {
        var summary = PaymentsWeek.Of(
        [
            Payment("Completed", 25_000, Wednesday.AddDays(-2), provider: "Monobank"),
            Payment("Accepted", 10_000, Wednesday, method: "Cash"),
            Payment("Refunded", 35_000, Wednesday),
            Payment("RefundOwed", 5_000, Wednesday),
            Payment("Pending", 99_000, Wednesday),
            Payment("Completed", 77_000, Wednesday.AddDays(-9), provider: "Monobank"),
        ], Wednesday, Utc);

        Assert.Equal(35_000, summary.TotalKopecks);
        Assert.Equal(25_000, summary.DayKopecks[0]);
        Assert.Equal(10_000, summary.DayKopecks[2]);
        Assert.Equal(2, summary.TodayIndex);
    }

    [Fact]
    public void Week_StartsOnMonday_SoASundayPaymentBelongsToTheWeekBefore()
    {
        var sunday = new DateTimeOffset(2026, 11, 8, 12, 0, 0, TimeSpan.Zero);
        var monday = new DateTimeOffset(2026, 11, 9, 12, 0, 0, TimeSpan.Zero);

        var summary = PaymentsWeek.Of([Payment("Completed", 10_000, sunday, provider: "Monobank")], monday, Utc);

        Assert.Equal(0, summary.TotalKopecks);
        Assert.Equal(0, summary.TodayIndex);
    }

    [Fact]
    public void Summary_DrawsTheSumInWholeHryvnias_SevenBars_AndTodayAsTheSaturatedOne()
    {
        var summary = PaymentsWeek.Of([Payment("Completed", 845_000, Wednesday.AddDays(-2), provider: "Monobank")], Wednesday, Utc);

        var cut = Render<PaymentsWeekSummary>(p => p.Add(c => c.Summary, summary));

        Assert.Equal(AdminMoneyDisplay.FormatCompact(845_000), cut.Find("[data-testid=payments-week-sum]").TextContent.Trim());
        Assert.DoesNotContain("}", cut.Markup);
        Assert.Equal(7, cut.FindAll("[data-testid=payments-week-bar]").Count);
        Assert.Single(cut.FindAll(".pws-day--today"));
        Assert.Equal("img", cut.Find(".pws-bars").GetAttribute("role"));
        Assert.Contains(AdminMoneyDisplay.FormatCompact(845_000), cut.Find(".pws-bars").GetAttribute("aria-label"));
        Assert.Contains("pws-h10", cut.FindAll("[data-testid=payments-week-bar]")[0].ClassList);
        Assert.Contains("pws-h0", cut.FindAll("[data-testid=payments-week-bar]")[1].ClassList);
    }

    [Theory]
    [InlineData("Completed", "Monobank", null, "К")]
    [InlineData("Accepted", null, "Cash", "М")]
    [InlineData("Refunded", "Monobank", null, "↩")]
    [InlineData("RefundOwed", null, "Cash", "↩")]
    [InlineData("Pending", "Monobank", null, null)]
    public void Mark_IsCardOnTheSpotOrReturned_AndNothingWhereNoMoneyMoved(string status, string? provider, string? method, string? mark) =>
        Assert.Equal(mark, PaymentsWeek.MarkOf(Payment(status, 10_000, Wednesday, provider, method)));

    [Fact]
    public void ReceivedRow_LeadsWithTheTime_EndsWithTheMark_AndKeepsItsSumPlain()
    {
        var item = new PaymentFeedItem(Payment("Completed", 25_000, Wednesday, provider: "Monobank"));

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item));

        Assert.Equal("Ірина Мороз", cut.Find(".lr-name").TextContent.Trim());
        Assert.Equal("Мобільність", cut.Find(".lr-detail").TextContent.Trim());
        Assert.Equal("К", cut.Find(".lr-mark").TextContent.Trim());
        Assert.Equal("250 ₴", cut.Find(".lr-amount").TextContent.Trim());
        Assert.Empty(cut.FindAll(".lr-amount--struck"));
        Assert.Matches(@"^\d\d:\d\d$", cut.Find(".lr-time").TextContent.Trim());
    }

    [Theory]
    [InlineData("Refunded")]
    [InlineData("RefundOwed")]
    public void ReturnedRow_StrikesTheSumThrough_AndShowsTheReturnMark(string status)
    {
        var item = new PaymentFeedItem(Payment(status, 35_000, Wednesday, provider: "Monobank"));

        var cut = Render<FlowCard>(p => p.Add(c => c.Item, item));

        Assert.Equal("↩", cut.Find(".lr-mark").TextContent.Trim());
        Assert.Equal("350 ₴", cut.Find(".lr-amount--struck").TextContent.Trim());
    }

    [Fact]
    public void DaySum_AddsTheKeptMoneyOfThatDayOnly()
    {
        var rows = new List<PaymentDto?>
        {
            Payment("Completed", 25_000, Wednesday, provider: "Monobank"),
            null,
            Payment("Refunded", 35_000, Wednesday.AddMinutes(-5)),
            Payment("Accepted", 10_000, Wednesday.AddMinutes(-10), method: "Cash"),
            Payment("Completed", 77_000, Wednesday.AddDays(-1), provider: "Monobank"),
        };

        Assert.Equal(35_000, PaymentsWeek.DaySum(rows, 0, Utc));
        Assert.Equal(77_000, PaymentsWeek.DaySum(rows, 4, Utc));
    }
}

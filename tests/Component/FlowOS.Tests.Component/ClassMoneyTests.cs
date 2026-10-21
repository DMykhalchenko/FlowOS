// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Web.Feed;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #8142 (D14-H8, DEC-370): the sums and the words of the host's two money lines on a class row — «2 не оплатили · 700 ₴», «Поверніть 3 оплати · 1 050 ₴».
public sealed class ClassMoneyTests : FlowOSTestContext
{
    private static readonly Guid SlotA = Guid.NewGuid();
    private static readonly Guid SlotB = Guid.NewGuid();
    private static readonly CultureInfo Uk = CultureInfo.GetCultureInfo("uk-UA");

    [Fact]
    public void TheTally_CountsAndSumsDebtsAndRefundsPerClass()
    {
        var result = ClassMoneyTally.Of(
            [(SlotA, 35_000), (SlotA, 35_000), (SlotB, 10_000)],
            [(SlotA, 5_000), (SlotB, 20_000), (SlotB, 30_000)]);

        Assert.Equal(new ClassMoney(2, 70_000, 1, 5_000), result[SlotA]);
        Assert.Equal(new ClassMoney(1, 10_000, 2, 50_000), result[SlotB]);
    }

    [Fact]
    public void ADebtOrRefundOfNothing_IsAnItemAboutToClose_AndCountsForNoOne()
    {
        var result = ClassMoneyTally.Of([(SlotA, 0)], [(SlotA, 0)]);

        Assert.Empty(result);
    }

    [Theory]
    [InlineData(70_000L, "700")]
    [InlineData(105_000L, "1\u00A0050")]
    [InlineData(35_050L, "350.50")]
    [InlineData(100_000_000L, "1\u00A0000\u00A0000")]
    public void TheSum_IsWholeHryvniasWhenWhole_GroupedByThousands(long kopecks, string expected) =>
        Assert.Equal(expected, ClassMoneyText.Sum(kopecks, CultureInfo.InvariantCulture));

    [Theory]
    [InlineData(1, "One")]
    [InlineData(21, "One")]
    [InlineData(2, "Few")]
    [InlineData(4, "Few")]
    [InlineData(22, "Few")]
    [InlineData(5, "Many")]
    [InlineData(11, "Many")]
    [InlineData(12, "Many")]
    [InlineData(14, "Many")]
    [InlineData(20, "Many")]
    [InlineData(111, "Many")]
    public void ThePluralForm_FollowsUkrainianRules(int count, string form) =>
        Assert.Equal("ClassRow.AlertRefund" + form, ClassMoneyText.Plural(count, "ClassRow.AlertRefund"));

    // The host's line is about what the SPACE holds. A person's own item (a student's) sits in a tenant too, but it is not the studio's money to chase; the proof it was
    // never read is that the client never asked for a scope — it would have thrown.
    [Fact]
    public async Task APersonsOwnItems_AreNotTheHostsMoney_AndAreNeverRead()
    {
        var rows = new[]
        {
            Row(ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, forSpace: false),
            Row(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, forSpace: false),
            Row(ActionItemType.MarkAttendance, ActionItemSubjectKind.Slot, forSpace: true),
        };

        var result = await new ClassMoneyClient(new ThrowingScopeFactory()).GetAsync(rows, CancellationToken.None);

        Assert.Empty(result);
    }

    private static ActionItemRow Row(ActionItemType type, ActionItemSubjectKind kind, bool forSpace) =>
        new(new FlowOS.Modules.Notifications.Application.Queries.ActionItemDto(
                Guid.NewGuid(), type, kind, Guid.NewGuid(), null, DateTimeOffset.UtcNow.AddHours(-1), null,
                FlowOS.Modules.Notifications.Domain.ActionItems.ActionItemStatus.Open, null, forSpace, Guid.NewGuid()),
            "Class", SlotA);

    private sealed class ThrowingScopeFactory : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => throw new InvalidOperationException("a person's own item must not be read");
    }

    // One form for every count (A-1): «Без оплати: N · сума ₴», never a verb with a gender.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(21)]
    public void TheUnpaidLine_HasOneForm_ForEveryCount(int count)
    {
        var localizer = Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>>();

        var line = ClassMoneyText.Unpaid(new ClassMoney(count, 70_000, 0, 0), localizer, CultureInfo.InvariantCulture);

        Assert.Equal($"Unpaid: {count} · 700 ₴", line);
    }

    // #8150, board Statuses: «Оплатіть до 09:00 · 350 ₴». The time is the studio's wall clock; a deadline on another studio day names the day; none says only the sum.
    [Fact]
    public void ThePayByLine_NamesTheTimeToday_TheDayWhenLater_AndOnlyTheSumWithoutADeadline()
    {
        var localizer = Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>>();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 10, 21, 7, 0, 0, TimeSpan.Zero));
        var studio = new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), clock);
        var dueToday = new DateTimeOffset(2026, 10, 21, 9, 0, 0, TimeSpan.Zero);
        var dueLater = new DateTimeOffset(2026, 10, 23, 9, 0, 0, TimeSpan.Zero);

        var today = ClassMoneyText.PayBy(35_000, dueToday, studio, localizer, CultureInfo.InvariantCulture);
        var later = ClassMoneyText.PayBy(35_000, dueLater, studio, localizer, CultureInfo.InvariantCulture);
        var none = ClassMoneyText.PayBy(35_000, null, studio, localizer, CultureInfo.InvariantCulture);

        Assert.Equal($"Pay by {studio.ToDisplay(dueToday):HH:mm} · 350 ₴", today);
        Assert.Equal($"Pay by {studio.ToDisplay(dueLater).ToString("d MMM, HH:mm", CultureInfo.InvariantCulture)} · 350 ₴", later);
        Assert.Equal("Pay · 350 ₴", none);
    }

    [Fact]
    public void NoDebt_AndNoRefund_SayNothing()
    {
        var none = new ClassMoney(0, 0, 0, 0);
        var localizer = Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>>();

        Assert.Null(ClassMoneyText.Unpaid(none, localizer, Uk));
        Assert.Null(ClassMoneyText.Refund(none, localizer, Uk));
    }

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Overview;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// #7462 (DEC-268) — the arithmetic of the overview of a space: the periods in the owner's zone, the comparison, the fill, the weeks.
public sealed class SpaceOverviewCalculatorTests
{
    private static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    private static DateTimeOffset Utc(int year, int month, int day, int hour = 12) => new(year, month, day, hour, 0, 0, TimeSpan.Zero);

    private static DateTime Local(int month, int day, int hour = 19) => new(2026, month, day, hour, 0, 0);

    [Fact]
    public void AWeek_RunsMondayToSunday_AndThePreviousOneIsTheWeekBefore()
    {
        var (current, previous) = SpaceOverviewCalculator.Windows(OverviewPeriod.Week, Utc(2026, 10, 14), Kyiv);

        Assert.Equal(new DateOnly(2026, 10, 12), current.FirstDay);
        Assert.Equal(new DateOnly(2026, 10, 18), current.LastDay);
        Assert.Equal(new DateOnly(2026, 10, 5), previous.FirstDay);
        Assert.Equal(new DateOnly(2026, 10, 11), previous.LastDay);
        Assert.Equal(current.FromUtc, previous.ToUtc);
    }

    [Fact]
    public void AMonthAndAQuarter_AreCalendarOnes_AndThePreviousIsTheOneBefore()
    {
        var (month, previousMonth) = SpaceOverviewCalculator.Windows(OverviewPeriod.Month, Utc(2026, 11, 15), Kyiv);
        var (quarter, previousQuarter) = SpaceOverviewCalculator.Windows(OverviewPeriod.Quarter, Utc(2026, 11, 15), Kyiv);

        Assert.Equal((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), (month.FirstDay, month.LastDay));
        Assert.Equal((new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)), (previousMonth.FirstDay, previousMonth.LastDay));
        Assert.Equal((new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31)), (quarter.FirstDay, quarter.LastDay));
        Assert.Equal((new DateOnly(2026, 7, 1), new DateOnly(2026, 9, 30)), (previousQuarter.FirstDay, previousQuarter.LastDay));
    }

    // The period is the owner's: at 23:30Z on the 31st it is already November in Kyiv, and at 21:30Z on the 31st it is still October.
    [Fact]
    public void ThePeriod_IsReadInTheOwnersZone_NotUtc()
    {
        var (late, _) = SpaceOverviewCalculator.Windows(OverviewPeriod.Month, Utc(2026, 10, 31, 21), Kyiv);
        var (after, _) = SpaceOverviewCalculator.Windows(OverviewPeriod.Month, Utc(2026, 10, 31, 23), Kyiv);

        Assert.Equal(10, late.FirstDay.Month);
        Assert.Equal(11, after.FirstDay.Month);
        Assert.Equal(Utc(2026, 10, 31, 22), after.FromUtc);
    }

    // The clocks go back on 25 October 2026: that day has 25 hours, and the month still starts at the owner's midnight.
    [Fact]
    public void AMonthStartsAtTheOwnersMidnight_AcrossTheClockChange()
    {
        var (october, _) = SpaceOverviewCalculator.Windows(OverviewPeriod.Month, Utc(2026, 10, 15), Kyiv);
        var (november, _) = SpaceOverviewCalculator.Windows(OverviewPeriod.Month, Utc(2026, 11, 15), Kyiv);

        Assert.Equal(Utc(2026, 9, 30, 21), october.FromUtc);
        Assert.Equal(Utc(2026, 10, 31, 22), november.FromUtc);
        Assert.Equal(november.FromUtc, october.ToUtc);
    }

    [Theory]
    [InlineData(112, 100, 12)]
    [InlineData(80, 100, -20)]
    [InlineData(100, 100, 0)]
    public void ThePercentChange_IsAgainstThePreviousPeriod(long current, long previous, int expected)
        => Assert.Equal(expected, SpaceOverviewCalculator.PercentChange(current, previous));

    [Theory]
    [InlineData(0)]
    [InlineData(null)]
    public void ThereIsNoComparison_WhenThePreviousPeriodIsEmptyOrUnknown(int? previous)
        => Assert.Null(SpaceOverviewCalculator.PercentChange(50, previous));

    [Fact]
    public void TheChangeOfAShare_IsInPoints()
    {
        Assert.Equal(4, SpaceOverviewCalculator.PointsChange(0.72, 0.68));
        Assert.Equal(-4, SpaceOverviewCalculator.PointsChange(0.68, 0.72));
        Assert.Null(SpaceOverviewCalculator.PointsChange(0.72, null));
    }

    [Fact]
    public void TheFill_IsThePlacesTaken_OverThePlacesOfTheClosedClasses()
    {
        var fill = SpaceOverviewCalculator.Fill([new ClosedClass("Хатха", Local(10, 5), 10, 6), new ClosedClass("Хатха", Local(10, 7), 10, 8)]);

        Assert.Equal(0.7, fill);
    }

    [Fact]
    public void AClassThatTookMoreThanItHolds_CountsAsFull_AndOneWithNoCapacityHasNoPlacesToFill()
    {
        var fill = SpaceOverviewCalculator.Fill([new ClosedClass("A", Local(10, 5), 10, 14), new ClosedClass("B", Local(10, 6), 10, 5), new ClosedClass("C", Local(10, 7), 0, 9)]);

        Assert.Equal(0.75, fill);
    }

    [Fact]
    public void TheFill_IsUnknown_WhenNoClassHasPlaces()
    {
        Assert.Null(SpaceOverviewCalculator.Fill([]));
        Assert.Null(SpaceOverviewCalculator.Fill([new ClosedClass("A", Local(10, 5), 0, 3)]));
    }

    [Fact]
    public void TheRows_GroupAClassByTitleAndTimeOfDay_FullestFirst()
    {
        var rows = SpaceOverviewCalculator.ClassRows(
        [
            new ClosedClass("Вечірня віньяса", Local(10, 5), 10, 10),
            new ClosedClass("Вечірня віньяса", Local(10, 7), 10, 9),
            new ClosedClass("Хатха", Local(10, 6, 8), 10, 6),
            new ClosedClass("Пілатес", Local(10, 10, 10), 10, 4),
        ]);

        Assert.Equal(["Вечірня віньяса", "Хатха", "Пілатес"], rows.Select(r => r.Title));
        Assert.Equal(0.95, rows[0].Fill);
        Assert.Equal(2, rows[0].Classes);
        Assert.Equal([DayOfWeek.Monday, DayOfWeek.Wednesday], rows[0].Days);
        Assert.Equal(new TimeOnly(19, 0), rows[0].StartTime);
    }

    [Fact]
    public void ASameTitleAtAnotherTime_IsAnotherRow()
    {
        var rows = SpaceOverviewCalculator.ClassRows([new ClosedClass("Хатха", Local(10, 6, 8), 10, 6), new ClosedClass("Хатха", Local(10, 8, 19), 10, 3)]);

        Assert.Equal(2, rows.Count);
    }

    [Fact]
    public void TheWeeks_OfAMonth_AreMondayWeeksAndTheOneHoldingTodayIsUnfinished()
    {
        var now = Utc(2026, 10, 14);
        var (current, _) = SpaceOverviewCalculator.Windows(OverviewPeriod.Month, now, Kyiv);
        var range = SpaceOverviewCalculator.WeeksRange(OverviewPeriod.Month, current, Kyiv);

        var weeks = SpaceOverviewCalculator.Weeks(
            range, [new ClosedClass("A", Local(10, 5), 10, 7), new ClosedClass("A", Local(10, 8), 10, 3), new ClosedClass("A", Local(10, 13), 10, 4)], now, Kyiv);

        Assert.Equal(new DateOnly(2026, 9, 28), weeks[0].FirstDay);
        Assert.Equal(new DateOnly(2026, 11, 1), weeks[^1].LastDay);
        Assert.Equal(5, weeks.Count);
        Assert.Equal([0, 10, 4, 0, 0], weeks.Select(w => w.Attendance));
        Assert.Equal([false, false, true, false, false], weeks.Select(w => w.IsUnfinished));
    }

    [Fact]
    public void TheWeeks_OfAWeek_AreTheFiveEndingWithIt()
    {
        var now = Utc(2026, 10, 14);
        var (current, _) = SpaceOverviewCalculator.Windows(OverviewPeriod.Week, now, Kyiv);

        var weeks = SpaceOverviewCalculator.Weeks(SpaceOverviewCalculator.WeeksRange(OverviewPeriod.Week, current, Kyiv), [], now, Kyiv);

        Assert.Equal(SpaceOverviewCalculator.WeeksShownForAWeek, weeks.Count);
        Assert.True(weeks[^1].IsUnfinished);
        Assert.Equal(new DateOnly(2026, 9, 14), weeks[0].FirstDay);
    }

    [Fact]
    public void TheIncomeTotal_IsTheTwoHalvesAddedOnce_AndUnknownWhenAHalfIs()
    {
        Assert.Equal(48_200, new OverviewIncome(39_800, 8_400, null).TotalKopecks);
        Assert.Null(new OverviewIncome(39_800, null, null).TotalKopecks);
        Assert.Null(new OverviewIncome(null, 8_400, 1).TotalKopecks);
    }
}

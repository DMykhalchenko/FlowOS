// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Overview;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// #7468 — how the overview writes its numbers: the change, the weeks, the days of a class.
public sealed class OverviewFormatterTests
{
    private static readonly CultureInfo Uk = new("uk-UA");

    [Fact]
    public void TheChange_IsAnArrowAndAPercent_OrNothingWhenThereIsNoPreviousPeriod()
    {
        Assert.Equal((OverviewFormatter.Trend.Up, 12), OverviewFormatter.Change(112, 100));
        Assert.Equal((OverviewFormatter.Trend.Down, 20), OverviewFormatter.Change(80, 100));
        Assert.Equal((OverviewFormatter.Trend.Same, 0), OverviewFormatter.Change(100, 100));
        Assert.Null(OverviewFormatter.Change(100, 0));
        Assert.Null(OverviewFormatter.Change(100, null));
    }

    [Fact]
    public void TheChangeOfAShare_IsInPoints()
    {
        Assert.Equal((OverviewFormatter.Trend.Up, 4), OverviewFormatter.ChangeInPoints(0.72, 0.68));
        Assert.Equal((OverviewFormatter.Trend.Down, 4), OverviewFormatter.ChangeInPoints(0.68, 0.72));
        Assert.Null(OverviewFormatter.ChangeInPoints(0.72, null));
    }

    [Fact]
    public void AWeek_IsItsDaysShort_AndItsMonthInTheLongLabel()
    {
        var week = new OverviewWeek(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 7), 38, false);
        var across = new OverviewWeek(new DateOnly(2026, 10, 26), new DateOnly(2026, 11, 1), 10, false);

        Assert.Equal("1–7", OverviewFormatter.WeekShort(week));
        Assert.Equal("26–1", OverviewFormatter.WeekShort(across));
        Assert.StartsWith("1–7 жовт", OverviewFormatter.WeekLong(week, Uk));
    }

    [Fact]
    public void TheMonths_AreNamedAsAMonthAndAsADate()
    {
        Assert.Equal("жовтень", OverviewFormatter.MonthName(new DateOnly(2026, 10, 1), Uk));
        Assert.Equal("вересня", OverviewFormatter.MonthGenitive(new DateOnly(2026, 9, 1), Uk));
    }

    [Fact]
    public void AClassRow_ListsItsDaysInWeekOrder_ThenItsTime()
    {
        var row = new OverviewClassFill("Вечірня віньяса", [DayOfWeek.Monday, DayOfWeek.Wednesday], new TimeOnly(19, 0), 8, 0.94);

        Assert.Equal("пн, ср · 19:00", OverviewFormatter.ClassWhen(row, Uk));
        Assert.Equal("94", OverviewFormatter.Percent(row.Fill));
    }
}

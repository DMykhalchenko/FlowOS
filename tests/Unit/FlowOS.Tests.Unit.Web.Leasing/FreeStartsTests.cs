// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Leasing;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

public sealed class FreeStartsTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;
    private static readonly DateTimeOffset Midnight = new(2026, 10, 20, 0, 0, 0, TimeSpan.Zero);

    private static List<HallHour> Day(params (int Hour, HallHourKind Kind)[] marks)
    {
        var kinds = marks.ToDictionary(m => m.Hour, m => m.Kind);
        return [.. Enumerable.Range(0, 24).Select(h => new HallHour(Midnight.AddHours(h), kinds.GetValueOrDefault(h, HallHourKind.Free)))];
    }

    [Fact]
    public void ARunOfFreeHoursGivesEveryStartThatFitsTheDuration()
    {
        var hours = Day([.. Enumerable.Range(0, 24).Where(h => h is < 9 or > 12).Select(h => (h, HallHourKind.NotOffered))]);

        var starts = FindFreeHallsHandler.FreeStarts(hours, 120, null, Utc);

        Assert.Equal([Midnight.AddHours(9), Midnight.AddHours(10), Midnight.AddHours(11)], starts);
    }

    [Fact]
    public void AnHourAndAHalfNeedsBothHoursItTouches_AndANinetyMinuteWindowFromTheLastFreeHourIsNotOffered()
    {
        var hours = Day([.. Enumerable.Range(0, 24).Where(h => h is < 9 or > 11).Select(h => (h, HallHourKind.NotOffered))]);

        var starts = FindFreeHallsHandler.FreeStarts(hours, 90, null, Utc);

        Assert.Equal([Midnight.AddHours(9), Midnight.AddHours(10)], starts);
    }

    [Theory]
    [InlineData(HallHourKind.OwnSchedule)]
    [InlineData(HallHourKind.Rented)]
    [InlineData(HallHourKind.NotOffered)]
    public void AnyBusyHourBreaksTheRunWhateverTheReason(HallHourKind reason)
    {
        var hours = Day((10, reason));

        var starts = FindFreeHallsHandler.FreeStarts(hours, 120, null, Utc);

        Assert.DoesNotContain(Midnight.AddHours(9), starts);
        Assert.DoesNotContain(Midnight.AddHours(10), starts);
        Assert.Contains(Midnight.AddHours(11), starts);
    }

    [Fact]
    public void NotBeforeReadsTheStudiosWallClock()
    {
        var kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
        var start = new DateTimeOffset(2026, 10, 20, 6, 0, 0, TimeSpan.Zero); // 09:00 in Kyiv (EEST, +3)
        var hours = new List<HallHour> { new(start, HallHourKind.Free), new(start.AddHours(1), HallHourKind.Free) };

        var starts = FindFreeHallsHandler.FreeStarts(hours, 60, new TimeOnly(10, 0), kyiv);

        Assert.Equal([start.AddHours(1)], starts);
    }

    [Fact]
    public void ADurationLongerThanTheDayHasNoStart()
    {
        Assert.Empty(FindFreeHallsHandler.FreeStarts(Day(), 25 * 60, null, Utc));
    }
}

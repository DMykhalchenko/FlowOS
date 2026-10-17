// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Domain.Rentals;
using Xunit;

namespace FlowOS.Tests.Unit.Leasing.Domain;

public sealed class RentalHoursTests
{
    private static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    // 2026-10-19 is a Monday; Kyiv is UTC+3 until 2026-10-25 and UTC+2 after.
    private static DateTimeOffset Utc(int day, int hour, int minute = 0) => new(2026, 10, day, hour, minute, 0, TimeSpan.Zero);

    private static RentalHours MondayNineToSix() => RentalHours.Of([(DayOfWeek.Monday, 9 * 60, 18 * 60)]);

    [Fact]
    public void ClosedCoversNothing_AndAllDayCoversAnything()
    {
        Assert.True(RentalHours.Closed.IsClosed);
        Assert.False(RentalHours.Closed.Covers(Utc(19, 10), Utc(19, 11), TimeZoneInfo.Utc));
        Assert.False(RentalHours.AllDay.IsClosed);
        Assert.True(RentalHours.AllDay.Covers(Utc(19, 0), Utc(20, 0), TimeZoneInfo.Utc));
    }

    [Theory]
    [InlineData(9, 0, 10, 0, true)]
    [InlineData(17, 0, 18, 0, true)]
    [InlineData(8, 59, 10, 0, false)]
    [InlineData(17, 30, 18, 1, false)]
    public void AWindowIsCoveredOnlyInsideTheSpanOfItsDay(int fromH, int fromM, int toH, int toM, bool covered)
        => Assert.Equal(covered, MondayNineToSix().Covers(Utc(19, fromH, fromM), Utc(19, toH, toM), TimeZoneInfo.Utc));

    [Fact]
    public void ADayWithoutASpan_CoversNothing()
        => Assert.False(MondayNineToSix().Covers(Utc(20, 10), Utc(20, 11), TimeZoneInfo.Utc));

    [Fact]
    public void AWindowAcrossMidnight_IsNotCovered_EvenIfBothDaysAreOpenAllDay()
        => Assert.False(RentalHours.AllDay.Covers(Utc(19, 23), Utc(20, 1), TimeZoneInfo.Utc));

    [Fact]
    public void AWindowEndingAtTheMidnightThatClosesTheSpan_IsCovered()
    {
        var evening = RentalHours.Of([(DayOfWeek.Monday, 18 * 60, RentalHours.MinutesInDay)]);

        Assert.True(evening.Covers(Utc(19, 21), Utc(19, 22), TimeZoneInfo.Utc));
        Assert.True(evening.Covers(Utc(19, 22), Utc(19, 23), TimeZoneInfo.Utc));
        Assert.False(MondayNineToSix().Covers(Utc(19, 17), Utc(19, 18, 30), TimeZoneInfo.Utc));
    }

    [Fact]
    public void TheDayAndTheClockAreTheHallsLocalOnes()
    {
        // 06:00-07:00 UTC on Monday is 09:00-10:00 in Kyiv (UTC+3): inside 09:00-18:00 there, outside it in UTC.
        Assert.True(MondayNineToSix().Covers(Utc(19, 6), Utc(19, 7), Kyiv));
        Assert.False(MondayNineToSix().Covers(Utc(19, 6), Utc(19, 7), TimeZoneInfo.Utc));
        // 22:00 UTC on Sunday is already Monday 01:00 in Kyiv, which is not open.
        Assert.False(MondayNineToSix().Covers(Utc(18, 22), Utc(18, 23), Kyiv));
    }

    [Fact]
    public void TheClockFollowsTheDstChange()
    {
        var hours = RentalHours.Of([(DayOfWeek.Monday, 9 * 60, 10 * 60)]);

        // 06:00 UTC is 09:00 Kyiv before the change on 25 October (UTC+3) and 08:00 after it (UTC+2).
        Assert.True(hours.Covers(Utc(19, 6), Utc(19, 7), Kyiv));
        Assert.False(hours.Covers(Utc(26, 6), Utc(26, 7), Kyiv));
        Assert.True(hours.Covers(Utc(26, 7), Utc(26, 8), Kyiv));
    }

    [Fact]
    public void TheStoredFormRoundTrips()
    {
        var hours = RentalHours.Of([(DayOfWeek.Monday, 540, 1080), (DayOfWeek.Sunday, 600, 720)]);

        var back = RentalHours.Decode(hours.Encode());

        Assert.Equal((540, 1080), back.SpanOf(DayOfWeek.Monday));
        Assert.Equal((600, 720), back.SpanOf(DayOfWeek.Sunday));
        Assert.Null(back.SpanOf(DayOfWeek.Tuesday));
        Assert.Equal(RentalHours.Closed, RentalHours.Decode(RentalHours.Closed.Encode()));
        Assert.Equal(RentalHours.Closed, RentalHours.Decode(null));
    }

    [Theory]
    [InlineData(-1, 60)]
    [InlineData(60, 60)]
    [InlineData(120, 60)]
    [InlineData(0, RentalHours.MinutesInDay + 1)]
    public void ASpanThatCannotExist_IsRefused(int from, int to)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => RentalHours.Of([(DayOfWeek.Monday, from, to)]));

        Assert.Equal("rental_terms.hours_span_invalid", ex.Message);
    }

    [Fact]
    public void ADayStatedTwice_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            RentalHours.Of([(DayOfWeek.Monday, 60, 120), (DayOfWeek.Monday, 180, 240)]));

        Assert.Equal("rental_terms.hours_day_repeated", ex.Message);
    }
}

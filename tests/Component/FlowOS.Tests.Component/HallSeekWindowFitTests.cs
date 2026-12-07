// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Web.Leasing;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X63u (#12320 layer 9): a freed window tells a teacher only when it holds a whole occurrence of the request — future, on a day they asked for, wide enough for the duration at an offered start.
public sealed class HallSeekWindowFitTests
{
    private static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    // Tuesday 2026-12-15 is a winter date, so Kyiv is UTC+2 and local 19:00 is 17:00 UTC.
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    private static readonly HallSeekWhen TuesdayEvening = new(HallSeekDays.Tuesday, HallSeekPartsOfDay.Evening, null);

    private static DateTimeOffset Local(int day, int hour, int minute = 0) => new DateTimeOffset(2026, 12, day, hour, minute, 0, TimeSpan.Zero).AddHours(-2);

    private static bool Holds(HallSeekWhen when, DateTimeOffset start, DateTimeOffset end, HallSeekDuration duration = HallSeekDuration.OneAndHalfHours) =>
        HallSeekWindowFit.Holds(when, duration, start, end, Now, Kyiv);

    [Fact]
    public void AWindowHoldingTheAskedOccurrenceOnAnAskedDay_Fits()
    {
        Assert.True(Holds(TuesdayEvening, Local(15, 19), Local(15, 21)));
        Assert.True(Holds(TuesdayEvening, Local(15, 18), Local(15, 22)));
    }

    [Fact]
    public void TheHalfHourAfterTheStart_IsAnOfferedStartToo()
    {
        Assert.True(Holds(TuesdayEvening, Local(15, 19, 30), Local(15, 21)));
    }

    [Fact]
    public void AWindowTooShortForTheDuration_DoesNotFit()
    {
        Assert.False(Holds(TuesdayEvening, Local(15, 19), Local(15, 20, 15)));
    }

    [Fact]
    public void AWindowOnAnotherDay_DoesNotFit()
    {
        Assert.False(Holds(TuesdayEvening, Local(16, 19), Local(16, 21)));
    }

    [Fact]
    public void AWindowInAnotherPartOfTheDay_DoesNotFit()
    {
        Assert.False(Holds(TuesdayEvening, Local(15, 9), Local(15, 11)));
    }

    [Fact]
    public void AWindowThatAlreadyBegan_DoesNotFit()
    {
        Assert.False(HallSeekWindowFit.Holds(TuesdayEvening, HallSeekDuration.OneAndHalfHours, Local(15, 19), Local(15, 21), Local(15, 19, 5), Kyiv));
    }

    [Fact]
    public void AnExactAskedTime_NeedsTheWholeOccurrenceFromThatTime()
    {
        var when = new HallSeekWhen(HallSeekDays.Tuesday, HallSeekPartsOfDay.None, new TimeOnly(18, 0));

        Assert.True(Holds(when, Local(15, 17, 30), Local(15, 20), HallSeekDuration.TwoHours));
        Assert.False(Holds(when, Local(15, 18, 45), Local(15, 21), HallSeekDuration.TwoHours));
    }

    [Fact]
    public void AWindowReadOnTheStudiosClock_NotOnUtc()
    {
        // 17:00 UTC is 19:00 in Kyiv in winter: the same instants read as Tuesday evening only on the space's own clock.
        Assert.True(Holds(TuesdayEvening, new DateTimeOffset(2026, 12, 15, 17, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 15, 19, 0, 0, TimeSpan.Zero)));
        Assert.False(Holds(TuesdayEvening, new DateTimeOffset(2026, 12, 15, 19, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 15, 21, 0, 0, TimeSpan.Zero)));
    }
}

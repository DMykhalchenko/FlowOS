using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Gamification.Domain;

// #7335, DEC-403 — the streak of weeks: Monday to Sunday on the studio's clock, a full week with no visit breaks it, the running week never
// does, and the last twelve weeks oldest first.
public sealed class WeeklyStreakTests
{
    private static readonly TimeZoneInfo Kyiv = TestStreakZone.Kyiv;

    // Friday 13 November 2026, 12:00 Kyiv (UTC+2). Its week starts on Monday 9 November.
    private static readonly DateTimeOffset Now = new(2026, 11, 13, 10, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset WeeksAgo(int weeks, int dayOfWeek = 1) =>
        new DateTimeOffset(2026, 11, 9, 9, 0, 0, TimeSpan.Zero).AddDays(-7 * weeks + dayOfWeek - 1);

    private static WeeklyStreak Of(params DateTimeOffset[] visits) => WeeklyStreak.Of(visits, Kyiv, Now);

    [Fact]
    public void NoVisits_IsNoStreak_AndTwelveEmptyWeeks()
    {
        var streak = Of();

        Assert.Equal(0, streak.Weeks);
        Assert.Equal(Enumerable.Repeat(0, 12), streak.LastWeeks);
    }

    [Fact]
    public void ThreeWeeksInARow_EndingThisWeek_IsThree()
    {
        Assert.Equal(3, Of(WeeksAgo(0), WeeksAgo(1), WeeksAgo(2)).Weeks);
    }

    [Fact]
    public void TheRunningWeek_WithNoVisitYet_DoesNotBreakTheStreak()
    {
        Assert.Equal(2, Of(WeeksAgo(1), WeeksAgo(2)).Weeks);
    }

    [Fact]
    public void AFullWeekWithNoVisit_BreaksIt_ThereIsNoGraceWeek()
    {
        Assert.Equal(1, Of(WeeksAgo(0), WeeksAgo(2), WeeksAgo(3)).Weeks);
        Assert.Equal(0, Of(WeeksAgo(2), WeeksAgo(3)).Weeks);
    }

    [Fact]
    public void SeveralVisitsInOneWeek_AreOneWeekOfTheStreak_AndAllCountInItsBar()
    {
        var streak = Of(WeeksAgo(0, dayOfWeek: 1), WeeksAgo(0, dayOfWeek: 3), WeeksAgo(0, dayOfWeek: 4));

        Assert.Equal(1, streak.Weeks);
        Assert.Equal(3, streak.LastWeeks[^1]);
    }

    [Fact]
    public void TheBars_AreTheLastTwelveWeeks_OldestFirst_AndOlderVisitsAreNotInThem()
    {
        var streak = Of(WeeksAgo(0), WeeksAgo(11), WeeksAgo(12));

        Assert.Equal(12, streak.LastWeeks.Count);
        Assert.Equal(1, streak.LastWeeks[0]);
        Assert.Equal(1, streak.LastWeeks[11]);
        Assert.Equal(2, streak.LastWeeks.Sum());
    }

    // The week is the studio's: Sunday 23:30 in Kyiv is still Sunday, though it is Sunday 21:30 in UTC; and 00:30 on Monday in Kyiv is the
    // next week, though it is still Sunday in UTC.
    [Fact]
    public void TheWeekBoundary_IsMondayMidnightOnTheStudiosClock_NotInUtc()
    {
        var sundayLateKyiv = new DateTimeOffset(2026, 11, 8, 21, 30, 0, TimeSpan.Zero);
        var mondayEarlyKyiv = new DateTimeOffset(2026, 11, 8, 22, 30, 0, TimeSpan.Zero);

        Assert.Equal(new DateOnly(2026, 11, 2), WeeklyStreak.WeekOf(sundayLateKyiv, Kyiv));
        Assert.Equal(new DateOnly(2026, 11, 9), WeeklyStreak.WeekOf(mondayEarlyKyiv, Kyiv));
        Assert.Equal(new DateOnly(2026, 11, 2), WeeklyStreak.WeekOf(mondayEarlyKyiv, TimeZoneInfo.Utc));
    }

    [Fact]
    public void AWeekThatCrossesTheClockChange_IsStillOneWeek()
    {
        // Kyiv leaves summer time on Sunday 25 October 2026: Monday 19 and Sunday 25 are one week either side of it.
        var monday = new DateTimeOffset(2026, 10, 19, 6, 0, 0, TimeSpan.Zero);
        var sundayAfterTheChange = new DateTimeOffset(2026, 10, 25, 20, 0, 0, TimeSpan.Zero);

        Assert.Equal(WeeklyStreak.WeekOf(monday, Kyiv), WeeklyStreak.WeekOf(sundayAfterTheChange, Kyiv));
    }

    [Fact]
    public void AVisitAfterNow_IsNotCounted()
    {
        Assert.Equal(0, Of(Now.AddDays(10)).Weeks);
    }
}

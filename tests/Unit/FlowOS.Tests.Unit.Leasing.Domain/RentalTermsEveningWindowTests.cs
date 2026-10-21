using Xunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Tests.Unit.Leasing.Domain;

// DEC-284 D28-E1…E3, K15…K17 (owner answers 2026-10-18): the evening is a window «Від – До» that does not cross midnight and sits
// inside the hours offered; a rental is priced by half-hour step on the hall's local clock and a request off the grid is refused.
public sealed class RentalTermsEveningWindowTests
{
    private const int Hour = 10_000;
    private const int Evening = 20_000;

    private static readonly DateTimeOffset Now = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
    private static readonly TimeZoneInfo Kathmandu = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kathmandu");

    private static RentalTerms Terms(
        int fromHour = 18, int toMinutes = 22 * 60, bool weekendAllDay = false, RentalHours? hours = null,
        long hour = Hour, long evening = Evening) =>
        RentalTerms.Create(
            TenantId.New(), null, hour, evening, new TimeOnly(fromHour, 0), toMinutes, weekendAllDay,
            ConfirmationMode.Manual, 24, [], hours ?? RentalHours.AllDay, true, Now);

    private static DateTimeOffset Local(TimeZoneInfo zone, int y, int m, int d, int h, int min)
    {
        var local = new DateTime(y, m, d, h, min, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }

    private static DateTimeOffset Kyiv_(int y, int m, int d, int h, int min) => Local(Kyiv, y, m, d, h, min);

    // 2026-10-14 is a Wednesday; 2026-10-17 a Saturday.

    [Fact]
    public void TheEveningMayRunToMidnight()
    {
        var terms = Terms(toMinutes: RentalHours.MinutesInDay);

        Assert.Equal(RentalHours.MinutesInDay, terms.EveningToMinutes);
    }

    [Fact]
    public void TheDefaultEveningIsEighteenToTwentyTwo()
    {
        Assert.Equal(new TimeOnly(18, 0), RentalTerms.DefaultEveningFrom);
        Assert.Equal(22 * 60, RentalTerms.DefaultEveningToMinutes);
    }

    [Theory]
    [InlineData(22, 60)]
    [InlineData(18, 18 * 60)]
    [InlineData(18, 17 * 60)]
    [InlineData(18, RentalHours.MinutesInDay + 1)]
    [InlineData(18, 0)]
    public void AnEveningThatEndsAtOrBeforeItsStart_OrPastMidnight_IsRefused(int fromHour, int toMinutes)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Terms(fromHour, toMinutes));

        Assert.Equal("rental_terms.evening_window_invalid", ex.Message);
    }

    [Fact]
    public void AnEveningThatSticksOutOfAnyOpenDay_IsRefused_NotClipped()
    {
        // Open 09:00–21:00 on Wednesday only; the default evening 18:00–22:00 ends an hour after the day does.
        var hours = RentalHours.Of([(DayOfWeek.Wednesday, 9 * 60, 21 * 60)]);

        var ex = Assert.Throws<InvalidOperationException>(() => Terms(hours: hours));

        Assert.Equal("rental_terms.evening_outside_rental_hours", ex.Message);
    }

    [Fact]
    public void AnEveningThatStartsBeforeAnOpenDay_IsRefused()
    {
        var hours = RentalHours.Of([(DayOfWeek.Monday, 19 * 60, 23 * 60)]);

        var ex = Assert.Throws<InvalidOperationException>(() => Terms(hours: hours));

        Assert.Equal("rental_terms.evening_outside_rental_hours", ex.Message);
    }

    [Fact]
    public void AnEveningInsideEveryOpenDay_IsAccepted_AndAClosedDayIsNotChecked()
    {
        // Monday 08–23 holds 18–22; Tuesday has no span at all and so has nothing to hold it to.
        var hours = RentalHours.Of([(DayOfWeek.Monday, 8 * 60, 23 * 60)]);

        var terms = Terms(hours: hours);

        Assert.Equal(22 * 60, terms.EveningToMinutes);
    }

    [Fact]
    public void AStudioThatHasStatedNoHours_HasNoDayToCheckTheEveningAgainst()
    {
        var terms = Terms(hours: RentalHours.Closed);

        Assert.True(terms.IsRentable);
    }

    [Fact]
    public void ARefusedUpdate_LeavesTheEveningAsItWas()
    {
        var terms = Terms();

        Assert.Throws<InvalidOperationException>(() => terms.Update(
            Hour, Evening, new TimeOnly(22, 0), 60, false, ConfirmationMode.Manual, 24, [], RentalHours.AllDay, true, Now));

        Assert.Equal(new TimeOnly(18, 0), terms.EveningFrom);
        Assert.Equal(22 * 60, terms.EveningToMinutes);
    }

    [Theory]
    [InlineData(18, 15, 22 * 60)]
    [InlineData(18, 0, 22 * 60 - 10)]
    public void AnEveningWhoseBoundsAreOffTheHalfHourStep_IsRefused(int fromHour, int fromMinute, int toMinutes)
    {
        var from = new TimeOnly(fromHour, fromMinute);

        var ex = Assert.Throws<InvalidOperationException>(() => RentalTerms.Create(
            TenantId.New(), null, Hour, Evening, from, toMinutes, false, ConfirmationMode.Manual, 24, [], RentalHours.AllDay, true, Now));

        Assert.Equal("rental_terms.evening_window_invalid", ex.Message);
    }

    // What the migration leaves: hours 09–21 that were never checked against an evening running to midnight. EF fills the private
    // setter on materialisation; the test does the same, because no path through the domain can build this state any more.
    private static RentalTerms MigratedRow()
    {
        var row = RentalTerms.Create(
            TenantId.New(), null, Hour, Evening, new TimeOnly(17, 0), RentalHours.MinutesInDay, false, ConfirmationMode.Manual, 24, [],
            RentalHours.Closed, true, Now);
        typeof(RentalTerms).GetProperty(nameof(RentalTerms.Hours))!.SetValue(row, RentalHours.Of([(DayOfWeek.Monday, 9 * 60, 21 * 60)]));
        return row;
    }

    [Fact]
    public void ARowFromBeforeTheWindow_CanBeSavedForAnUnrelatedEdit()
    {
        var row = MigratedRow();

        row.Update(
            12_000, Evening, row.EveningFrom, row.EveningToMinutes, row.WeekendAllDayEvening, ConfirmationMode.Manual, 12, [], row.Hours, true, Now);

        Assert.Equal(12_000, row.HourPriceKopecks);
        Assert.Equal(RentalHours.MinutesInDay, row.EveningToMinutes);
    }

    [Fact]
    public void ARowFromBeforeTheWindow_IsCheckedOnceTheEveningChanges()
    {
        var row = MigratedRow();

        var ex = Assert.Throws<InvalidOperationException>(() => row.Update(
            Hour, Evening, row.EveningFrom, 23 * 60, false, ConfirmationMode.Manual, 24, [], row.Hours, true, Now));

        Assert.Equal("rental_terms.evening_outside_rental_hours", ex.Message);
    }

    [Fact]
    public void ARowFromBeforeTheWindow_IsCheckedOnceTheHoursChange()
    {
        var row = MigratedRow();
        var later = RentalHours.Of([(DayOfWeek.Monday, 9 * 60, 20 * 60)]);

        var ex = Assert.Throws<InvalidOperationException>(() => row.Update(
            Hour, Evening, row.EveningFrom, row.EveningToMinutes, false, ConfirmationMode.Manual, 24, [], later, true, Now));

        Assert.Equal("rental_terms.evening_outside_rental_hours", ex.Message);
    }

    [Fact]
    public void PriceOf_ChargesTheStepsInsideTheWindowAtTheEveningRate_AndTheRestAtTheHourRate()
    {
        var terms = Terms();
        var start = Kyiv_(2026, 10, 14, 21, 30);

        // 21:30 is the last evening step, 22:00 is already the day rate: (20 000 + 10 000) / 2.
        Assert.Equal(15_000, terms.PriceOf(start, start.AddHours(1), Kyiv));
    }

    [Fact]
    public void PriceOf_ADayAcrossTheWindowBorder_IsTheSumOfItsSteps()
    {
        var terms = Terms();
        var start = Kyiv_(2026, 10, 14, 17, 0);

        // 17:00 and 17:30 are day steps (10 000 each), 18:00, 18:30 and 19:00 are evening steps (20 000 each): 80 000 / 2.
        Assert.Equal(40_000, terms.PriceOf(start, start.AddMinutes(150), Kyiv));
    }

    [Fact]
    public void PriceOf_EveningToMidnight_ChargesTheLastStepAtTheEveningRate()
    {
        var terms = Terms(toMinutes: RentalHours.MinutesInDay);
        var start = Kyiv_(2026, 10, 14, 23, 0);

        Assert.Equal(Evening, terms.PriceOf(start, start.AddHours(1), Kyiv));
    }

    [Fact]
    public void PriceOf_EighteenToHalfPastNineteen_IsOneAndAHalfEveningHours()
    {
        var terms = Terms();
        var start = Kyiv_(2026, 10, 14, 18, 0);

        Assert.Equal(30_000, terms.PriceOf(start, start.AddMinutes(90), Kyiv));
    }

    [Fact]
    public void PriceOf_SumsTheStepsBeforeHalving_SoAnOddRateLosesNoKopeck()
    {
        var terms = Terms(hour: 10_001);
        var start = Kyiv_(2026, 10, 14, 10, 0);

        // One step: 10 001 / 2 = 5 000.5 → 5 001. A whole hour: 20 002 / 2 = 10 001, not 5 001 + 5 001 = 10 002.
        Assert.Equal(5_001, terms.PriceOf(start, start.AddMinutes(30), Kyiv));
        Assert.Equal(10_001, terms.PriceOf(start, start.AddHours(1), Kyiv));
    }

    [Fact]
    public void PriceOf_OnTheSaturday_WithTheWeekendOption_EveryStepIsEvening()
    {
        var terms = Terms(weekendAllDay: true);
        var start = Kyiv_(2026, 10, 17, 9, 0);

        Assert.Equal(Evening, terms.PriceOf(start, start.AddHours(1), Kyiv));
    }

    [Fact]
    public void PriceOf_OnTheSunday_WithTheWeekendOption_EveryStepIsEvening()
    {
        var terms = Terms(weekendAllDay: true);
        var start = Kyiv_(2026, 10, 18, 9, 0);

        Assert.Equal(Evening, terms.PriceOf(start, start.AddHours(1), Kyiv));
    }

    [Fact]
    public void PriceOf_OnTheSaturday_WithoutTheOption_FollowsTheWindow()
    {
        var terms = Terms(weekendAllDay: false);
        var start = Kyiv_(2026, 10, 17, 9, 0);

        Assert.Equal(Hour, terms.PriceOf(start, start.AddHours(1), Kyiv));
    }

    [Fact]
    public void PriceOf_OnAFriday_WithTheWeekendOption_StillFollowsTheWindow()
    {
        var terms = Terms(weekendAllDay: true);
        var start = Kyiv_(2026, 10, 16, 9, 0);

        Assert.Equal(Hour, terms.PriceOf(start, start.AddHours(1), Kyiv));
    }

    [Fact]
    public void PriceOf_TheWeekendIsJudgedOnTheHallsCalendar_NotOnUtc()
    {
        // Saturday 00:00–01:00 in Kyiv is Friday 21:00–22:00 in UTC.
        var start = Kyiv_(2026, 10, 17, 0, 0);

        Assert.Equal(DayOfWeek.Friday, start.UtcDateTime.DayOfWeek);
        Assert.Equal(Evening, Terms(weekendAllDay: true).PriceOf(start, start.AddHours(1), Kyiv));
        Assert.Equal(Hour, Terms(weekendAllDay: false).PriceOf(start, start.AddHours(1), Kyiv));
    }

    [Fact]
    public void PriceOf_AcrossTheAutumnClockChange_PricesTheRealStepsOnTheLocalClock()
    {
        // Kyiv ends summer time on 2026-10-25: 04:00 EEST becomes 03:00 EET, so 00:00–04:00 local is FIVE real hours (ten steps).
        var terms = Terms(toMinutes: RentalHours.MinutesInDay);
        var start = Kyiv_(2026, 10, 25, 0, 0);
        var end = Kyiv_(2026, 10, 25, 4, 0);

        Assert.Equal(TimeSpan.FromHours(5), end - start);
        Assert.Equal(5 * Hour, terms.PriceOf(start, end, Kyiv));
    }

    // Owner 2026-10-18: the grid binds NEW requests only. PriceOf is what confirming an old Pending request calls, so it must price a
    // window that is off the grid — by the minute, as it always was — instead of refusing it.
    [Fact]
    public void PriceOf_AnOldOffGridWindow_IsPricedByTheMinute_NotRefused()
    {
        var terms = Terms();
        var start = Kyiv_(2026, 10, 14, 18, 10);

        // 50 evening minutes: 50 × 20 000 / 60 = 16 666.67 → 16 667.
        Assert.Equal(16_667, terms.PriceOf(start, start.AddMinutes(50), Kyiv));
    }

    [Fact]
    public void PriceOf_AnOffGridWindowAcrossTheBorder_SplitsAtTheBorderMinute()
    {
        var terms = Terms();
        var start = Kyiv_(2026, 10, 14, 17, 45);

        // 15 day minutes + 30 evening minutes: (15 × 10 000 + 30 × 20 000) / 60 = 12 500.
        Assert.Equal(12_500, terms.PriceOf(start, start.AddMinutes(45), Kyiv));
    }

    [Fact]
    public void PriceOf_OnTheGrid_IsExactlyTheSumOfTheStepRatesHalved()
    {
        // The minute formula and the step formula are the same number on the grid, for an odd rate too.
        var terms = Terms(hour: 10_001, evening: 20_003);
        var start = Kyiv_(2026, 10, 14, 17, 0);

        // Steps 17:00 and 17:30 at 10 001, 18:00, 18:30, 19:00 at 20 003: (2 × 10 001 + 3 × 20 003) / 2 = 80 011 / 2 = 40 005.5 → 40 006.
        Assert.Equal(40_006, terms.PriceOf(start, start.AddMinutes(150), Kyiv));
    }

    [Fact]
    public void EnsureOnStep_JudgesTheHallsClock_NotUtc()
    {
        // Nepal is UTC+05:45: local 18:00 is 12:15 UTC. On the hall's grid it is a whole step; on a UTC grid it would be off it.
        var start = Local(Kathmandu, 2026, 10, 14, 18, 0);

        Assert.Equal(15, start.UtcDateTime.Minute);
        RentalTerms.EnsureOnStep(start, start.AddMinutes(90), Kathmandu);

        var ex = Assert.Throws<InvalidOperationException>(() => RentalTerms.EnsureOnStep(start, start.AddMinutes(90), TimeZoneInfo.Utc));
        Assert.Equal("hall_rental.window_not_on_step", ex.Message);
    }

    [Fact]
    public void EnsureOnStep_KyivSummerAndWinterOffsetsDoNotMoveTheGrid()
    {
        var summer = Kyiv_(2026, 7, 14, 18, 0);
        var winter = Kyiv_(2026, 12, 14, 18, 0);

        RentalTerms.EnsureOnStep(summer, summer.AddMinutes(90), Kyiv);
        RentalTerms.EnsureOnStep(winter, winter.AddMinutes(90), Kyiv);
    }

    [Fact]
    public void EnsureOnStep_AnEighteenToHalfPastNineteenRental_Passes()
    {
        var start = Kyiv_(2026, 10, 14, 18, 0);

        RentalTerms.EnsureOnStep(start, start.AddMinutes(90), Kyiv);
    }
}

// #8146 — the evening a form should OFFER for given hours: the default 18–22 clipped to every open day, so the domain's own rule (`evening_outside_rental_hours`) is never hit.
public sealed class RentalTermsEveningWindowWithinTests
{
    private static RentalHours Weekdays(int from, int to) =>
        RentalHours.Of(new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday }.Select(d => (d, from, to)));

    [Fact]
    public void TheDailyPreset_KeepsTheDefaultEvening()
    {
        var window = RentalTerms.EveningWindowWithin(RentalHours.Of(Enum.GetValues<DayOfWeek>().Select(d => (d, 8 * 60, 22 * 60))));

        Assert.Equal((new TimeOnly(18, 0), 22 * 60), window);
    }

    [Fact]
    public void TheWeekdaysPreset_ClipsTheEveningToTheHoursItEndsAt()
    {
        var window = RentalTerms.EveningWindowWithin(Weekdays(9 * 60, 21 * 60));

        Assert.Equal((new TimeOnly(18, 0), 21 * 60), window);
    }

    [Fact]
    public void TheEarliestEndAndTheLatestStartOfAnyOpenDayWin()
    {
        var hours = RentalHours.Of([(DayOfWeek.Monday, 8 * 60, 22 * 60), (DayOfWeek.Tuesday, 19 * 60, 23 * 60), (DayOfWeek.Wednesday, 10 * 60, 20 * 60)]);

        Assert.Equal((new TimeOnly(19, 0), 20 * 60), RentalTerms.EveningWindowWithin(hours));
    }

    [Fact]
    public void TheBoundsMoveInwardOntoTheHalfHourGrid()
    {
        var hours = RentalHours.Of([(DayOfWeek.Monday, 18 * 60 + 10, 21 * 60 + 40)]);

        Assert.Equal((new TimeOnly(18, 30), 21 * 60 + 30), RentalTerms.EveningWindowWithin(hours));
    }

    [Theory]
    [InlineData(8, 17)]    // the hall closes before the evening starts
    [InlineData(23, 24)]   // it opens after the evening has ended
    public void WhenTheHoursLeaveNoEvening_ThereIsNone(int fromHour, int toHour) =>
        Assert.Null(RentalTerms.EveningWindowWithin(Weekdays(fromHour * 60, toHour * 60)));

    [Fact]
    public void ClosedHours_HaveNoEvening() => Assert.Null(RentalTerms.EveningWindowWithin(RentalHours.Closed));

    [Theory]
    [InlineData(9, 21)]
    [InlineData(8, 22)]
    [InlineData(18, 20)]
    public void WhatItOffers_IsWhatTheDomainAccepts(int fromHour, int toHour)
    {
        var hours = Weekdays(fromHour * 60, toHour * 60);
        var window = RentalTerms.EveningWindowWithin(hours)!.Value;

        var terms = RentalTerms.Create(
            TenantId.New(), null, 30_000, 40_000, window.From, window.ToMinutes, false, ConfirmationMode.Manual, 24, [], hours, true, DateTimeOffset.UtcNow);

        Assert.Equal(window.ToMinutes, terms.EveningToMinutes);
    }
}

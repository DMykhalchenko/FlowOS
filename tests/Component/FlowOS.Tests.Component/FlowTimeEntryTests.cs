// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// D47-P3 (#10828, layer 3d-1): what a person types into the time field and which marks the chips offer — the rules, without a browser.
public sealed class FlowTimeEntryTests
{
    [Theory]
    [InlineData("1900", 1, "19:00")]
    [InlineData("19:00", 1, "19:00")]
    [InlineData("19.00", 1, "19:00")]
    [InlineData("19,30", 1, "19:30")]
    [InlineData("930", 1, "09:30")]
    [InlineData("9:30", 1, "09:30")]
    [InlineData("0930", 1, "09:30")]
    [InlineData("19", 1, "19:00")]
    [InlineData("9", 1, "09:00")]
    [InlineData("  22:45 ", 5, "22:45")]
    [InlineData("0000", 1, "00:00")]
    [InlineData("2359", 1, "23:59")]
    [InlineData("07:30", 30, "07:30")]
    [InlineData("19:20", 5, "19:20")]
    public void ADigitEntry_BecomesA24HourTime(string typed, int step, string expected)
    {
        Assert.True(FlowTimeEntry.TryParse(typed, step, out var value, out var problem));
        Assert.Equal(expected, value);
        Assert.Equal(TimeEntryProblem.None, problem);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("24:00")]
    [InlineData("2400")]
    [InlineData("19:60")]
    [InlineData("1960")]
    [InlineData("7pm")]
    [InlineData("19:5")]
    [InlineData("19:00:00")]
    [InlineData("12345")]
    [InlineData("-1:30")]
    [InlineData("٣٠:٠٠")]
    public void WhatIsNotATime_IsRefused_AndSaysSo(string? typed)
    {
        Assert.False(FlowTimeEntry.TryParse(typed, 1, out var value, out var problem));
        Assert.Equal(string.Empty, value);
        Assert.Equal(TimeEntryProblem.NotATime, problem);
    }

    [Theory]
    [InlineData("07:15", 30)]
    [InlineData("0745", 30)]
    [InlineData("19:10", 15)]
    [InlineData("19:30", 60)]
    [InlineData("19:03", 5)]
    public void ATimeTheStepCannotRepresent_IsItsOwnProblem(string typed, int step)
    {
        Assert.False(FlowTimeEntry.TryParse(typed, step, out var value, out var problem));
        Assert.Equal(string.Empty, value);
        Assert.Equal(TimeEntryProblem.OffStep, problem);
    }

    [Fact]
    public void UnderAOneMinuteStep_AnyMinuteIsAccepted()
    {
        Assert.True(FlowTimeEntry.TryParse("19:07", 1, out var value, out _));
        Assert.Equal("19:07", value);
    }

    [Theory]
    [InlineData(1, 96)]
    [InlineData(5, 96)]
    [InlineData(15, 96)]
    [InlineData(30, 48)]
    [InlineData(60, 24)]
    public void TheChips_AreTheQuarterHoursTheStepCanRepresent(int step, int expectedCount)
    {
        var slots = FlowTimeEntry.Slots(step, stored: null);

        Assert.Equal(expectedCount, slots.Count);
        Assert.Equal("00:00", slots[0]);
        Assert.Equal(step >= 60 ? "23:00" : step >= 30 ? "23:30" : "23:45", slots[^1]);
        Assert.Equal(slots.OrderBy(s => s, StringComparer.Ordinal), slots);
        Assert.All(slots, s => Assert.Matches(@"^([01]\d|2[0-3]):[0-5]\d$", s));
    }

    [Fact]
    public void AStoredTimeTheGridCannotRepresent_IsAddedNotRounded()
    {
        var slots = FlowTimeEntry.Slots(30, stored: "22:37");

        Assert.Equal(49, slots.Count);
        Assert.Contains("22:37", slots);
        Assert.Equal(slots.OrderBy(s => s, StringComparer.Ordinal), slots);
    }

    [Fact]
    public void AStoredTimeOnTheGrid_IsNotDuplicated_AndANonTimeIsIgnored()
    {
        Assert.Equal(96, FlowTimeEntry.Slots(5, stored: "19:30").Count);
        Assert.Equal(96, FlowTimeEntry.Slots(5, stored: "soon").Count);
        Assert.Equal(96, FlowTimeEntry.Slots(5, stored: "25:00").Count);
    }

    [Theory]
    [InlineData("00:00", DayPeriod.Morning)]
    [InlineData("06:15", DayPeriod.Morning)]
    [InlineData("11:59", DayPeriod.Morning)]
    [InlineData("12:00", DayPeriod.Day)]
    [InlineData("16:59", DayPeriod.Day)]
    [InlineData("17:00", DayPeriod.Evening)]
    [InlineData("19:45", DayPeriod.Evening)]
    [InlineData("23:45", DayPeriod.Evening)]
    public void ATimeBelongsToThePartOfTheDayTheBoardsDraw(string time, DayPeriod expected)
        => Assert.Equal(expected, FlowTimeEntry.PeriodOf(time));

    [Fact]
    public void TheThreeParts_CoverTheDayOnce()
    {
        var slots = FlowTimeEntry.Slots(1, stored: null);
        var parts = Enum.GetValues<DayPeriod>().Select(p => FlowTimeEntry.InPeriod(slots, p)).ToList();

        Assert.Equal(slots.Count, parts.Sum(p => p.Count));
        Assert.Equal(48, parts[0].Count);
        Assert.Equal(20, parts[1].Count);
        Assert.Equal(28, parts[2].Count);
        Assert.Equal("17:00", parts[2][0]);
    }

    [Theory]
    [InlineData("19", "19:00,19:15,19:30,19:45")]
    [InlineData("193", "19:30")]
    [InlineData("1930", "19:30")]
    [InlineData("19:3", "19:30")]
    [InlineData("9", "09:00,09:15,09:30,09:45")]
    [InlineData("09", "09:00,09:15,09:30,09:45")]
    [InlineData("0", "00:00,00:15,00:30,00:45,01:00,01:15,01:30,01:45,02:00,02:15,02:30,02:45,03:00,03:15,03:30,03:45,04:00,04:15,04:30,04:45,05:00,05:15,05:30,05:45,06:00,06:15,06:30,06:45,07:00,07:15,07:30,07:45,08:00,08:15,08:30,08:45,09:00,09:15,09:30,09:45")]
    [InlineData("25", "")]
    public void ATypedPrefix_KeepsTheRowsItBeginsWith(string typed, string expected)
    {
        var slots = FlowTimeEntry.Slots(15, stored: null);

        var kept = FlowTimeEntry.Matching(slots, typed);

        var expectedRows = expected.Length == 0 ? Array.Empty<string>() : expected.Split(',');

        Assert.Equal(expectedRows, kept.ToArray());
    }

    // 18:00–18:45 is taken (the board TimePhone). The start is inclusive, the end is not: a class may begin when the last one ends.
    private static readonly IReadOnlyList<TimeBusySpan> Taken = [new(18 * 60, 18 * 60 + 45, "Pilates для спини"), new(20 * 60, 21 * 60)];

    [Theory]
    [InlineData("17:45", 60, TimeChipState.Crossing)]
    [InlineData("17:00", 60, TimeChipState.Free)]
    [InlineData("17:00", 75, TimeChipState.Crossing)]
    [InlineData("18:00", 60, TimeChipState.Busy)]
    [InlineData("18:30", 45, TimeChipState.Busy)]
    [InlineData("18:45", 60, TimeChipState.Free)]
    [InlineData("18:45", 90, TimeChipState.Crossing)]
    [InlineData("19:00", 60, TimeChipState.Free)]
    [InlineData("19:15", 60, TimeChipState.Crossing)]
    [InlineData("20:30", 60, TimeChipState.Busy)]
    [InlineData("21:00", 60, TimeChipState.Free)]
    [InlineData("12:00", 0, TimeChipState.Free)]
    [InlineData("17:59", 0, TimeChipState.Free)]
    [InlineData("17:59", 2, TimeChipState.Crossing)]
    public void AChipIsBusy_OrCrossing_OrFree_AgainstWhatIsTaken(string time, int duration, TimeChipState expected)
        => Assert.Equal(expected, FlowTimeEntry.StateOf(time, duration, Taken));

    // ── D52-X42 (#10828 layer 3e): the evening of the host, and a series of days ──

    [Theory]
    [InlineData("11:59", 17 * 60, DayPeriod.Morning)]
    [InlineData("16:59", 17 * 60, DayPeriod.Day)]
    [InlineData("17:00", 17 * 60, DayPeriod.Evening)]
    [InlineData("17:45", 18 * 60, DayPeriod.Day)]
    [InlineData("18:00", 18 * 60, DayPeriod.Evening)]
    [InlineData("12:00", 9 * 60, DayPeriod.Evening)]
    [InlineData("11:59", 9 * 60, DayPeriod.Morning)]
    public void TheEvening_StartsAtTheHostsEveningFrom_ButNeverBeforeTheDay(string time, int eveningFrom, DayPeriod expected)
        => Assert.Equal(expected, FlowTimeEntry.PeriodOf(time, eveningFrom));

    [Fact]
    public void AHostsEveningFrom_MovesTheChipsBetweenDayAndEvening_AndKeepsTheDayWhole()
    {
        var slots = FlowTimeEntry.Slots(1, stored: null);
        var parts = Enum.GetValues<DayPeriod>().Select(p => FlowTimeEntry.InPeriod(slots, p, 18 * 60)).ToList();

        Assert.Equal(slots.Count, parts.Sum(p => p.Count));
        Assert.Equal(48, parts[0].Count);
        Assert.Equal(24, parts[1].Count);
        Assert.Equal(24, parts[2].Count);
        Assert.Equal("18:00", parts[2][0]);
        Assert.Equal("17:45", parts[1][^1]);
    }

    // A series of three days: the first has Pilates at 18:00–18:45, the third has Віньяса at 18:30–19:30, the second is free.
    private static readonly IReadOnlyList<TimeBusyDay> Series =
    [
        new("пт 16.10", [new TimeBusySpan(18 * 60, 18 * 60 + 45, "Pilates для спини")]),
        new("пн 19.10", []),
        new("ср 21.10", [new TimeBusySpan(18 * 60 + 30, 19 * 60 + 30, "Вечірня віньяса")]),
    ];

    [Theory]
    [InlineData("18:00", 60, TimeChipState.Busy)]
    [InlineData("19:00", 60, TimeChipState.Busy)]
    [InlineData("19:30", 60, TimeChipState.Free)]
    [InlineData("17:30", 60, TimeChipState.Crossing)]
    [InlineData("17:45", 60, TimeChipState.Crossing)]
    [InlineData("18:45", 60, TimeChipState.Busy)]
    [InlineData("12:00", 60, TimeChipState.Free)]
    public void OverSeveralDays_AChipIsStruckWhenItIsTakenOnAnyDay_AndTonedWhenOnlyAClassWouldRunIntoOne(string time, int duration, TimeChipState expected)
        => Assert.Equal(expected, FlowTimeEntry.StateOverDays(time, duration, Series));

    [Fact]
    public void NoDays_EveryChipIsFree_AndNothingIsTaken()
    {
        Assert.Equal(TimeChipState.Free, FlowTimeEntry.StateOverDays("18:00", 60, null));
        Assert.Equal(TimeChipState.Free, FlowTimeEntry.StateOverDays("18:00", 60, []));
        Assert.Empty(FlowTimeEntry.TakenOn("18:00", null));
    }

    [Fact]
    public void TheDaysATimeIsTakenOn_AreListedInTheOrderGiven_EachWithItsStretch()
    {
        var taken = FlowTimeEntry.TakenOn("18:30", Series);

        Assert.Equal(["пт 16.10", "ср 21.10"], taken.Select(t => t.Day.Label));
        Assert.Equal(["Pilates для спини", "Вечірня віньяса"], taken.Select(t => t.Span.Reason));
        Assert.Equal(["ср 21.10"], FlowTimeEntry.TakenOn("19:15", Series).Select(t => t.Day.Label));
        Assert.Empty(FlowTimeEntry.TakenOn("19:30", Series));
    }

    [Fact]
    public void TheStretchACrossingClassRunsInto_IsTheEarliestOnAnyDay()
    {
        Assert.Equal(18 * 60, FlowTimeEntry.CrossedOn("17:30", 120, Series)!.FromMinutes);
        Assert.Equal(18 * 60 + 30, FlowTimeEntry.CrossedOn("18:15", 60, Series)!.FromMinutes);
        Assert.Null(FlowTimeEntry.CrossedOn("20:00", 60, Series));
    }

    [Fact]
    public void NothingTaken_EveryChipIsFree()
    {
        Assert.Equal(TimeChipState.Free, FlowTimeEntry.StateOf("18:00", 60, null));
        Assert.Equal(TimeChipState.Free, FlowTimeEntry.StateOf("18:00", 60, []));
    }

    [Fact]
    public void TheSpanAtAMoment_IsTheOneHoldingIt_AndTheSpanCrossedIsTheFirstThatBeginsInsideTheClass()
    {
        Assert.Equal("Pilates для спини", FlowTimeEntry.SpanAt("18:15", Taken)!.Reason);
        Assert.Null(FlowTimeEntry.SpanAt("18:45", Taken));
        Assert.Equal(20 * 60, FlowTimeEntry.SpanCrossed("18:45", 120, Taken)!.FromMinutes);
        Assert.Equal(18 * 60, FlowTimeEntry.SpanCrossed("17:30", 120, Taken)!.FromMinutes);
        Assert.Null(FlowTimeEntry.SpanCrossed("21:00", 120, Taken));
    }

    [Fact]
    public void NothingTyped_KeepsEveryRow()
    {
        var slots = FlowTimeEntry.Slots(15, stored: null);

        Assert.Equal(slots, FlowTimeEntry.Matching(slots, null));
        Assert.Equal(slots, FlowTimeEntry.Matching(slots, " :"));
    }
}

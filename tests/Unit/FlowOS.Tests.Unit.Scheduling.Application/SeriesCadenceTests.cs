// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class SeriesCadenceTests
{
    private static readonly DateTimeOffset Wednesday = new(2026, 12, 9, 17, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset[] Every(TimeSpan gap, int count) => [.. Enumerable.Range(0, count).Select(i => Wednesday + (gap * i))];

    [Fact]
    public void DatesAWeekApart_AreWeekly() => Assert.True(SeriesCadence.IsWeekly(Every(TimeSpan.FromDays(7), 4)));

    [Fact]
    public void ASkippedWeek_KeepsItWeekly() =>
        Assert.True(SeriesCadence.IsWeekly([Wednesday, Wednesday.AddDays(7), Wednesday.AddDays(21), Wednesday.AddDays(28)]));

    [Fact]
    public void AClockChange_ShiftingTheUtcHourByOne_KeepsItWeekly() =>
        Assert.True(SeriesCadence.IsWeekly([Wednesday, Wednesday.AddDays(7).AddHours(1), Wednesday.AddDays(14).AddHours(1)]));

    [Fact]
    public void ASingleClass_IsNotWeekly() => Assert.False(SeriesCadence.IsWeekly([Wednesday]));

    [Fact]
    public void NoDates_AreNotWeekly() => Assert.False(SeriesCadence.IsWeekly([]));

    [Fact]
    public void AMonthlySeries_IsNotWeekly() =>
        Assert.False(SeriesCadence.IsWeekly([Wednesday, Wednesday.AddDays(28), Wednesday.AddDays(56)]));

    [Fact]
    public void TwoDatesAFewDaysApart_AreNotWeekly() => Assert.False(SeriesCadence.IsWeekly([Wednesday, Wednesday.AddDays(3), Wednesday.AddDays(7)]));

    [Fact]
    public void EveryTwoWeeks_IsNotWeekly() => Assert.False(SeriesCadence.IsWeekly(Every(TimeSpan.FromDays(14), 3)));

    [Fact]
    public void TheOrderOfTheDates_DoesNotMatter() => Assert.True(SeriesCadence.IsWeekly([.. Every(TimeSpan.FromDays(7), 4).Reverse()]));
}

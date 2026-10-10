// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

/// <summary>
/// #7257 — when a reader's clock is "another" one. Asserted on both sides of real daylight-saving
/// boundaries, because the comparison is of offsets at an instant: a zone that matches the studio's in
/// July can differ from it in the week the two change over on different dates.
/// </summary>
public sealed class VisitorClockTests
{
    private static StudioTime Kyiv() =>
        new(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Scheduling:TimeZoneId"] = "Europe/Kyiv" }).Build());

    private static DateTimeOffset Utc(string instant) => DateTimeOffset.Parse(instant).ToUniversalTime();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("Not/AZone")]
    [InlineData("../../etc/passwd")]
    public void AZoneTheServerDoesNotKnow_IsNoClock(string? zone) =>
        Assert.Null(VisitorClock.Parse(zone, Kyiv()));

    [Fact]
    public void AnOverlongId_IsNoClock() =>
        Assert.Null(VisitorClock.Parse(new string('a', 65), Kyiv()));

    [Fact]
    public void TheStudiosOwnZone_NeverDiffers()
    {
        var clock = VisitorClock.Parse("Europe/Kyiv", Kyiv())!;

        Assert.False(clock.DiffersAt(Utc("2026-07-15T16:00:00Z")));
        Assert.False(clock.DiffersAt(Utc("2026-01-15T17:00:00Z")));
    }

    [Fact]
    public void AnotherNameForTheSameClock_DoesNotDiffer()
    {
        // Helsinki keeps Kyiv's offset and changes over on the same night.
        var clock = VisitorClock.Parse("Europe/Helsinki", Kyiv())!;

        Assert.False(clock.DiffersAt(Utc("2026-07-15T16:00:00Z")));
        Assert.False(clock.DiffersAt(Utc("2026-01-15T17:00:00Z")));
    }

    [Fact]
    public void AZoneWithNoDaylightSaving_DiffersOnlyForPartOfTheYear()
    {
        // Istanbul is +3 all year: Kyiv's clock in summer, an hour ahead of it in winter.
        var clock = VisitorClock.Parse("Europe/Istanbul", Kyiv())!;

        Assert.False(clock.DiffersAt(Utc("2026-07-15T16:00:00Z")));
        Assert.True(clock.DiffersAt(Utc("2026-01-15T17:00:00Z")));
    }

    [Fact]
    public void TheVisitorsTime_IsTheSameInstantOnTheirClock()
    {
        var clock = VisitorClock.Parse("Europe/Warsaw", Kyiv())!;
        var start = Utc("2026-07-15T17:00:00Z");

        Assert.True(clock.DiffersAt(start));
        Assert.Equal(19, clock.ToDisplay(start).Hour);
        Assert.Equal(start, clock.ToDisplay(start));
    }

    [Theory]
    [InlineData("2026-07-15T16:00:00Z", "GMT+3")]
    [InlineData("2026-01-15T17:00:00Z", "GMT+2")]
    public void TheStudiosOffset_IsTheOneInForceAtThatInstant(string instant, string expected) =>
        Assert.Equal(expected, VisitorClock.Parse("Europe/Warsaw", Kyiv())!.StudioOffsetLabel(Utc(instant)));

    [Theory]
    [InlineData(0, 0, "GMT")]
    [InlineData(3, 0, "GMT+3")]
    [InlineData(-4, 0, "GMT-4")]
    [InlineData(5, 30, "GMT+5:30")]
    [InlineData(-3, -30, "GMT-3:30")]
    [InlineData(13, 0, "GMT+13")]
    public void AnOffset_IsWrittenWithoutAZoneName(int hours, int minutes, string expected) =>
        Assert.Equal(expected, VisitorClock.OffsetLabel(new TimeSpan(hours, minutes, 0)));
}

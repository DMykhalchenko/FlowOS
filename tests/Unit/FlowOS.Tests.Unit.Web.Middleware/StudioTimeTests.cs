using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

/// <summary>
/// #3058 — the arithmetic that decides what "19:00" means.
///
/// These assert against REAL Kyiv offsets on both sides of the DST boundary, because a constant offset is
/// the mistake this class exists to avoid: Kyiv is +3 in summer and +2 in winter, and the production rows
/// already span both. A test that only ever exercised July would pass on a fix that corrupts every
/// January class.
/// </summary>
public sealed class StudioTimeTests
{
    private static StudioTime Kyiv() =>
        new(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Scheduling:TimeZoneId"] = "Europe/Kyiv" }).Build());

    [Theory]
    [InlineData("2026-07-15T19:00", "2026-07-15T16:00:00Z")] // summer, +3
    [InlineData("2026-01-15T19:00", "2026-01-15T17:00:00Z")] // winter, +2
    public void WhatTheAdminTyped_IsWallClockInTheStudiosZone_NotUtc(string typed, string expectedUtc)
    {
        Assert.True(Kyiv().TryParseWallClock(typed, out var utc));
        Assert.Equal(DateTimeOffset.Parse(expectedUtc).ToUniversalTime(), utc.ToUniversalTime());
    }

    [Theory]
    [InlineData("2026-07-15T16:00:00Z", 19)] // summer, +3
    [InlineData("2026-01-15T17:00:00Z", 19)] // winter, +2
    public void ATrueInstant_RendersAsTheWallClockAStudentReads(string storedUtc, int expectedHour)
    {
        var display = Kyiv().ToDisplay(DateTimeOffset.Parse(storedUtc).ToUniversalTime());

        Assert.Equal(expectedHour, display.Hour);
    }

    /// <summary>
    /// The round trip is the property that actually matters: whatever an admin types must come back
    /// unchanged to a reader in the same zone. Both halves being wrong in opposite directions ALSO
    /// satisfies "comes back unchanged" — which is exactly how this bug survived — so this test is not
    /// sufficient on its own, and the two above pin each half to a real offset separately.
    /// </summary>
    [Theory]
    [InlineData("2026-07-15T19:00")]
    [InlineData("2026-01-15T19:00")]
    public void TypedThenDisplayed_ComesBackUnchanged(string typed)
    {
        var studio = Kyiv();
        Assert.True(studio.TryParseWallClock(typed, out var utc));

        var display = studio.ToDisplay(utc);

        Assert.Equal(DateTime.Parse(typed).Hour, display.Hour);
        Assert.Equal(DateTime.Parse(typed).Date, display.Date);
    }

    /// <summary>
    /// An input that already carries a zone is an instant, not wall time. Re-interpreting it would shift
    /// it a second time — the same double-application that makes the data migration dangerous to re-run.
    /// </summary>
    [Fact]
    public void AnInputThatAlreadyCarriesAnOffset_IsNotReinterpreted()
    {
        Assert.True(Kyiv().TryParseWallClock("2026-07-15T16:00:00Z", out var utc));

        Assert.Equal(16, utc.ToUniversalTime().Hour);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a time")]
    public void UnparseableInput_IsRefused_RatherThanSilentlyBecomingNow(string? text)
    {
        Assert.False(Kyiv().TryParseWallClock(text, out _));
    }

    /// <summary>
    /// A config typo must not silently reinstate the defect. Falling back to UTC would make every studio
    /// wrong again in exactly the way that took this long to notice, so the fallback is the intended zone.
    /// </summary>
    [Fact]
    public void AnUnknownConfiguredZone_FallsBackToTheStudioDefault_NeverToUtc()
    {
        var studio = new StudioTime(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Scheduling:TimeZoneId"] = "Mars/Olympus_Mons" }).Build());

        Assert.Equal(StudioTime.DefaultTimeZoneId, studio.Id);
        Assert.NotEqual(TimeSpan.Zero, studio.OffsetAt(new DateTime(2026, 7, 15, 19, 0, 0)));
    }

    [Fact]
    public void NoConfiguredZone_UsesTheStudioDefault()
    {
        var studio = new StudioTime(new ConfigurationBuilder().Build());

        Assert.Equal(StudioTime.DefaultTimeZoneId, studio.Id);
    }

    [Theory]
    [InlineData(2026, 7, 15, 3)]
    [InlineData(2026, 1, 15, 2)]
    public void TheOffsetFollowsDst_SoAConstantWouldCorruptHalfTheRows(int y, int m, int d, int expectedHours)
    {
        Assert.Equal(TimeSpan.FromHours(expectedHours), Kyiv().OffsetAt(new DateTime(y, m, d, 19, 0, 0)));
    }
}

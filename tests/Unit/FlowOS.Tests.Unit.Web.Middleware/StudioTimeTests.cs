using FlowOS.Modules.Platform.Domain.Tenants;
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

    /// <summary>
    /// #5507 — a newly created <see cref="Tenant"/> and a <see cref="StudioTime"/> with no configured
    /// zone must agree on what "not yet customised" means. The two constants disagreeing (domain "UTC",
    /// Web "Europe/Kyiv") was the bug; this pins them to the same value rather than the same literal, so
    /// a future edit to either one alone fails loudly here instead of silently re-drifting.
    /// </summary>
    [Fact]
    public void DefaultTimeZoneId_MatchesTheDomainTenantDefault()
    {
        Assert.Equal(Tenant.DefaultTimeZoneId, StudioTime.DefaultTimeZoneId);
    }

    [Theory]
    [InlineData(2026, 7, 15, 3)]
    [InlineData(2026, 1, 15, 2)]
    public void TheOffsetFollowsDst_SoAConstantWouldCorruptHalfTheRows(int y, int m, int d, int expectedHours)
    {
        Assert.Equal(TimeSpan.FromHours(expectedHours), Kyiv().OffsetAt(new DateTime(y, m, d, 19, 0, 0)));
    }

    /// <summary>
    /// The boundary case that fails LOUDEST, and the reason display and query had to move together: a
    /// class at 00:30 Kyiv on the 1st is 21:30Z on the last day of the PREVIOUS month. A month window
    /// built at UTC midnight excludes it, so it does not show a wrong time — it vanishes from the
    /// calendar, while rendering perfectly anywhere it still appears. Missing data is a far harder symptom
    /// to read than a wrong number, which is why this is asserted rather than eyeballed.
    /// </summary>
    [Fact]
    public void AClassJustAfterStudioMidnight_FallsInsideItsOwnStudioMonth()
    {
        var studio = Kyiv();
        var classInstant = new DateTimeOffset(2026, 7, 31, 21, 30, 0, TimeSpan.Zero); // 00:30 Kyiv on 1 Aug

        var from = studio.StartOfMonth(2026, 8);
        var to = studio.StartOfMonth(2026, 9);

        Assert.InRange(classInstant, from, to);

        // And the UTC-midnight window that used to be built here would have dropped it — stated as an
        // assertion so the regression cannot come back quietly.
        var utcMidnight = new DateTimeOffset(new DateTime(2026, 8, 1), TimeSpan.Zero);
        Assert.True(classInstant < utcMidnight);
    }

    [Fact]
    public void AStudioDayRunsToTheEndOfItsLastHour_NotToUtcMidnight()
    {
        var studio = Kyiv();
        var lateClass = new DateTimeOffset(2026, 7, 20, 20, 30, 0, TimeSpan.Zero); // 23:30 Kyiv on the 20th

        Assert.InRange(lateClass, studio.StartOfDay(new DateTime(2026, 7, 20)),
            studio.EndOfDayExclusive(new DateTime(2026, 7, 20)));
    }

    [Fact]
    public void TodayIsTheStudiosDay_NotUtcs()
    {
        // Not asserting a fixed date — the property is that the studio's notion of "today" tracks its own
        // zone. Comparing to UtcNow.Date directly would make this test pass or fail by the hour it runs at.
        Assert.Equal(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv")).Date,
            Kyiv().Today);
    }

    // #8330 — whatever asks "has this already ended" (the calendar's «Майбутні») reads UtcNow from here, so it pins together with Today.
    [Fact]
    public void UtcNow_IsOnTheSameClockAsToday()
    {
        var pinned = new DateTimeOffset(2026, 7, 20, 20, 30, 0, TimeSpan.Zero); // 23:30 Kyiv on the 20th
        var studio = new StudioTime(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Scheduling:TimeZoneId"] = "Europe/Kyiv" }).Build(),
            new PinnedClock(pinned));

        Assert.Equal(pinned, studio.UtcNow);
        Assert.Equal(new DateTime(2026, 7, 20), studio.Today);
    }

    private sealed class PinnedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static StudioTime KyivAt(string utc) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Scheduling:TimeZoneId"] = "Europe/Kyiv" }).Build(),
            new PinnedClock(DateTimeOffset.Parse(utc)));

    // #8543. The next full hour in the studio and the end of a one-hour session from it.
    [Theory]
    [InlineData("2026-07-15T09:20:00Z", "2026-07-15T13:00", "2026-07-15T14:00")] // an ordinary summer afternoon, +3
    [InlineData("2026-01-15T09:20:00Z", "2026-01-15T12:00", "2026-01-15T13:00")] // winter, +2
    [InlineData("2026-07-15T20:30:00Z", "2026-07-16T00:00", "2026-07-16T01:00")] // across midnight
    [InlineData("2027-03-27T23:30:00Z", "2027-03-28T02:00", "2027-03-28T04:00")] // 02:00 + one real hour is 04:00 — the jump is inside it
    [InlineData("2027-03-28T00:30:00Z", "2027-03-28T04:00", "2027-03-28T05:00")] // 03:00 does not exist: start skips to 04:00
    [InlineData("2026-10-25T00:30:00Z", "2026-10-25T04:00", "2026-10-25T05:00")] // autumn, inside the repeated hour
    public void NextFullHour_IsARealHourLong_AndNeverAWallTimeTheZoneSkips(string now, string start, string end)
    {
        var (s, e) = KyivAt(now).NextFullHour();

        Assert.Equal(DateTime.Parse(start, System.Globalization.CultureInfo.InvariantCulture), s);
        Assert.Equal(DateTime.Parse(end, System.Globalization.CultureInfo.InvariantCulture), e);
    }

    [Theory]
    [InlineData("2027-03-27T23:30:00Z")]
    [InlineData("2027-03-28T00:30:00Z")]
    [InlineData("2027-03-28T01:05:00Z")]
    [InlineData("2026-10-25T00:30:00Z")]
    [InlineData("2026-10-25T01:30:00Z")]
    public void NextFullHour_StartToEnd_IsOneHourOfRealTime(string now)
    {
        var kyiv = KyivAt(now);
        var (s, e) = kyiv.NextFullHour();

        Assert.Equal(TimeSpan.FromHours(1), kyiv.FromWallClock(e) - kyiv.FromWallClock(s));
    }
}

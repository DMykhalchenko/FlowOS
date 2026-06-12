using FlowOS.Web.Scheduling;

namespace FlowOS.Tests.Component;

// Slot times are stored in UTC and must render in the studio's timezone (#945).
public sealed class ScheduleTimeFormatterTests
{
    [Fact]
    public void ToStudioLocal_ConvertsUtcToStudioTimezone_SummerOffset()
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
        var utc = new DateTimeOffset(2026, 6, 16, 7, 0, 0, TimeSpan.Zero);

        // Kyiv is UTC+3 (EEST) in June → 07:00Z is 10:00 local.
        Assert.Equal("Tue, 16 Jun 10:00", ScheduleTimeFormatter.ToStudioLocal(utc, tz));
    }

    [Fact]
    public void ToStudioLocal_HonoursDst_WinterOffset()
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
        var utc = new DateTimeOffset(2026, 1, 16, 7, 0, 0, TimeSpan.Zero);

        // Kyiv is UTC+2 (EET) in January → 07:00Z is 09:00 local.
        Assert.Equal("Fri, 16 Jan 09:00", ScheduleTimeFormatter.ToStudioLocal(utc, tz));
    }

    [Fact]
    public void ResolveTimeZone_FallsBackToUtc_ForNullOrUnknownId()
    {
        Assert.Equal(TimeZoneInfo.Utc, ScheduleTimeFormatter.ResolveTimeZone(null));
        Assert.Equal(TimeZoneInfo.Utc, ScheduleTimeFormatter.ResolveTimeZone("Mars/Olympus_Mons"));
    }

    [Fact]
    public void ResolveTimeZone_ResolvesValidIanaId()
    {
        Assert.Equal("Europe/Kyiv", ScheduleTimeFormatter.ResolveTimeZone("Europe/Kyiv").Id);
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Notifications;

namespace FlowOS.Tests.Component;

// #7149 — a stored quiet-hours window is shown to the viewer in their zone and an edit is converted back; both
// directions must name the same instant, and DST must follow the date rather than a fixed offset.
public class QuietHoursClockTests
{
    private static readonly DateTimeOffset Winter = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Summer = new(2026, 7, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Convert_MovesAWallClockTimeBetweenZones()
    {
        Assert.Equal(new TimeOnly(7, 0), QuietHoursClock.Convert(new TimeOnly(22, 0), "UTC", "Asia/Tokyo", Winter));
        Assert.Equal(new TimeOnly(13, 0), QuietHoursClock.Convert(new TimeOnly(22, 0), "Asia/Tokyo", "UTC", Winter));
    }

    [Fact]
    public void Convert_FollowsDaylightSavingOfTheReferenceDate()
    {
        Assert.Equal(new TimeOnly(0, 0), QuietHoursClock.Convert(new TimeOnly(22, 0), "UTC", "Europe/Kyiv", Winter));
        Assert.Equal(new TimeOnly(1, 0), QuietHoursClock.Convert(new TimeOnly(22, 0), "UTC", "Europe/Kyiv", Summer));
    }

    [Fact]
    public void Convert_RoundTripsBackToTheStoredTime()
    {
        var shown = QuietHoursClock.Convert(new TimeOnly(22, 30), "UTC", "America/New_York", Summer);
        Assert.Equal(new TimeOnly(22, 30), QuietHoursClock.Convert(shown, "America/New_York", "UTC", Summer));
    }

    [Fact]
    public void Convert_LeavesTheTimeAlone_ForTheSameOrAnUnknownZone()
    {
        Assert.Equal(new TimeOnly(22, 0), QuietHoursClock.Convert(new TimeOnly(22, 0), "UTC", "UTC", Winter));
        Assert.Equal(new TimeOnly(22, 0), QuietHoursClock.Convert(new TimeOnly(22, 0), "UTC", "Not/AZone", Winter));
    }
}

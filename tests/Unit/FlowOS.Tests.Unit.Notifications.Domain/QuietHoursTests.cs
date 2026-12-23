using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// #2861 — the quiet-hours window value object and the deferral policy. Times are evaluated in UTC here for
// determinism, with one timezone case to prove the conversion actually happens.
public sealed class QuietHoursTests
{
    [Fact]
    public void Create_RejectsAnInvalidTimezone()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => QuietHoursWindow.Create(new TimeOnly(22, 0), new TimeOnly(7, 0), "Not/AZone"));
        Assert.Equal("notification.quiet_hours_invalid_timezone", ex.Message);
    }

    [Fact]
    public void Create_RejectsAnEmptyWindow()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => QuietHoursWindow.Create(new TimeOnly(22, 0), new TimeOnly(22, 0), "UTC"));
        Assert.Equal("notification.quiet_hours_empty_window", ex.Message);
    }

    [Fact]
    public void Contains_SameDayWindow_IncludesInside_ExcludesOutside()
    {
        var window = QuietHoursWindow.Create(new TimeOnly(9, 0), new TimeOnly(17, 0), "UTC");

        Assert.True(window.Contains(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero)));
        Assert.False(window.Contains(new DateTimeOffset(2026, 1, 1, 8, 0, 0, TimeSpan.Zero)));
        Assert.False(window.Contains(new DateTimeOffset(2026, 1, 1, 17, 0, 0, TimeSpan.Zero))); // end is exclusive
    }

    [Fact]
    public void Contains_MidnightCrossingWindow_IncludesBothSidesOfMidnight()
    {
        var window = QuietHoursWindow.Create(new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC");

        Assert.True(window.Contains(new DateTimeOffset(2026, 1, 1, 23, 0, 0, TimeSpan.Zero)));  // evening
        Assert.True(window.Contains(new DateTimeOffset(2026, 1, 1, 2, 0, 0, TimeSpan.Zero)));   // early morning
        Assert.False(window.Contains(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero))); // midday
    }

    [Fact]
    public void EndsAtUtc_MidnightCrossingWindow_ReturnsTomorrowsEnd_FromTheEveningSide()
    {
        var window = QuietHoursWindow.Create(new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC");
        var now = new DateTimeOffset(2026, 1, 1, 23, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateTimeOffset(2026, 1, 2, 7, 0, 0, TimeSpan.Zero), window.EndsAtUtc(now));
    }

    [Fact]
    public void EndsAtUtc_MidnightCrossingWindow_ReturnsTodaysEnd_FromTheMorningSide()
    {
        var window = QuietHoursWindow.Create(new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC");
        var now = new DateTimeOffset(2026, 1, 2, 2, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateTimeOffset(2026, 1, 2, 7, 0, 0, TimeSpan.Zero), window.EndsAtUtc(now));
    }

    [Fact]
    public void StartsAtUtc_MidnightCrossingWindow_ReturnsTodaysStart_FromTheEveningSide()
    {
        var window = QuietHoursWindow.Create(new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC");

        Assert.Equal(
            new DateTimeOffset(2026, 1, 1, 22, 0, 0, TimeSpan.Zero), window.StartsAtUtc(new DateTimeOffset(2026, 1, 1, 23, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void StartsAtUtc_MidnightCrossingWindow_ReturnsYesterdaysStart_FromTheMorningSide()
    {
        var window = QuietHoursWindow.Create(new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC");

        Assert.Equal(
            new DateTimeOffset(2026, 1, 1, 22, 0, 0, TimeSpan.Zero), window.StartsAtUtc(new DateTimeOffset(2026, 1, 2, 3, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void StartsAtUtc_SameDayWindow_ReturnsTodaysStart()
    {
        var window = QuietHoursWindow.Create(new TimeOnly(13, 0), new TimeOnly(15, 0), "UTC");

        Assert.Equal(
            new DateTimeOffset(2026, 1, 1, 13, 0, 0, TimeSpan.Zero), window.StartsAtUtc(new DateTimeOffset(2026, 1, 1, 14, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void StartsAtUtc_HonoursTheTimezone()
    {
        // 22:00 Kyiv in January is 20:00 UTC.
        var window = QuietHoursWindow.Create(new TimeOnly(22, 0), new TimeOnly(7, 0), "Europe/Kyiv");

        Assert.Equal(
            new DateTimeOffset(2026, 1, 1, 20, 0, 0, TimeSpan.Zero), window.StartsAtUtc(new DateTimeOffset(2026, 1, 2, 1, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Contains_HonoursTheTimezone_NotTheUtcClock()
    {
        // 22:00–07:00 in Kyiv (UTC+2 in January). 21:00 UTC == 23:00 Kyiv → inside; 06:00 UTC == 08:00 Kyiv → outside.
        var window = QuietHoursWindow.Create(new TimeOnly(22, 0), new TimeOnly(7, 0), "Europe/Kyiv");

        Assert.True(window.Contains(new DateTimeOffset(2026, 1, 1, 21, 0, 0, TimeSpan.Zero)));
        Assert.False(window.Contains(new DateTimeOffset(2026, 1, 1, 6, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void DeferUntil_NoWindow_DeliversNow()
    {
        Assert.Null(QuietHoursPolicy.DeferUntil(null, NotificationPriority.Normal, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void DeferUntil_Critical_BypassesTheWindow()
    {
        var window = QuietHoursWindow.Create(new TimeOnly(0, 0), new TimeOnly(23, 59), "UTC"); // almost all day
        Assert.Null(QuietHoursPolicy.DeferUntil(window, NotificationPriority.Critical, new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void DeferUntil_NormalInsideWindow_DefersToTheWindowEnd()
    {
        var window = QuietHoursWindow.Create(new TimeOnly(9, 0), new TimeOnly(17, 0), "UTC");
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateTimeOffset(2026, 1, 1, 17, 0, 0, TimeSpan.Zero),
            QuietHoursPolicy.DeferUntil(window, NotificationPriority.Normal, now));
    }

    [Fact]
    public void DeferUntil_NormalOutsideWindow_DeliversNow()
    {
        var window = QuietHoursWindow.Create(new TimeOnly(9, 0), new TimeOnly(17, 0), "UTC");
        var now = new DateTimeOffset(2026, 1, 1, 20, 0, 0, TimeSpan.Zero);

        Assert.Null(QuietHoursPolicy.DeferUntil(window, NotificationPriority.Normal, now));
    }

    // #6507 — DEC-005's platform floor, pinned so a future change to it is a deliberate diff here rather
    // than a silent drift felt only through RequestNotificationHandler's behaviour.
    [Fact]
    public void PlatformQuietHoursDefault_Is22To07Utc()
    {
        Assert.Equal(new TimeOnly(22, 0), PlatformQuietHoursDefault.Window.Start);
        Assert.Equal(new TimeOnly(7, 0), PlatformQuietHoursDefault.Window.End);
        Assert.Equal("UTC", PlatformQuietHoursDefault.Window.TimeZoneId);
    }

    [Fact]
    public void DeferUntil_PlatformDefault_NormalInsideWindow_DefersToTheWindowEnd()
    {
        var now = new DateTimeOffset(2026, 1, 15, 2, 0, 0, TimeSpan.Zero); // the 2am case from #6507
        Assert.Equal(new DateTimeOffset(2026, 1, 15, 7, 0, 0, TimeSpan.Zero),
            QuietHoursPolicy.DeferUntil(PlatformQuietHoursDefault.Window, NotificationPriority.Normal, now));
    }

    [Fact]
    public void DeferUntil_PlatformDefault_NormalOutsideWindow_DeliversNow()
    {
        var now = new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);
        Assert.Null(QuietHoursPolicy.DeferUntil(PlatformQuietHoursDefault.Window, NotificationPriority.Normal, now));
    }

    [Fact]
    public void DeferUntil_PlatformDefault_Critical_BypassesTheWindow()
    {
        var now = new DateTimeOffset(2026, 1, 15, 2, 0, 0, TimeSpan.Zero);
        Assert.Null(QuietHoursPolicy.DeferUntil(PlatformQuietHoursDefault.Window, NotificationPriority.Critical, now));
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.PowerSchedule;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Application.PowerSchedule;

public sealed class PowerOutageWindowReaderTests
{
    private static readonly DateOnly Today = new(2026, 11, 14);
    private static readonly PowerOutageWindow Evening = new(18 * 60, 20 * 60);

    // 2026-11-14 15:00 in Kyiv (UTC+2).
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 13, 0, 0, TimeSpan.Zero);

    private static PowerRegionSchedule Schedule(DateTimeOffset publishedAt, DateOnly? day = null, string queue = "GPV1.1") => new(
        "kyiv",
        publishedAt,
        new Dictionary<DateOnly, IReadOnlyDictionary<string, IReadOnlyList<PowerOutageWindow>>>
        {
            [day ?? Today] = new Dictionary<string, IReadOnlyList<PowerOutageWindow>> { [queue] = [Evening] },
        },
        [queue]);

    private static PowerOutageWindowReader Reader(PowerRegionSchedule? schedule, DateTimeOffset now) =>
        new(new FakeSnapshots(schedule), new FixedTimeProvider(now));

    [Fact]
    public void TodaysFreshSchedule_GivesTheQueuesWindows()
    {
        var published = Now.AddHours(-16); // the evening before — the normal state (owner 2026-11-14)

        var windows = Reader(Schedule(published), Now).WindowsFor("kyiv", "GPV1.1", Today);

        Assert.Equal([Evening], windows);
    }

    [Fact]
    public void APublicationExactlyTwentyFourHoursOld_StillShows_AndOneMinuteOlderDoesNot()
    {
        var atTheLimit = Reader(Schedule(Now.AddHours(-24)), Now).WindowsFor("kyiv", "GPV1.1", Today);
        var past = Reader(Schedule(Now.AddHours(-24).AddMinutes(-1)), Now).WindowsFor("kyiv", "GPV1.1", Today);

        Assert.Equal([Evening], atTheLimit);
        Assert.Empty(past);
    }

    [Fact]
    public void TomorrowsClass_HasNoLine_EvenWhenTheSourceHasThatDay()
    {
        var tomorrow = Today.AddDays(1);

        var windows = Reader(Schedule(Now.AddHours(-1), day: tomorrow), Now).WindowsFor("kyiv", "GPV1.1", tomorrow);

        Assert.Empty(windows);
    }

    [Fact]
    public void ADayTheSourceDoesNotHold_HasNoLine()
    {
        var windows = Reader(Schedule(Now.AddHours(-1), day: Today.AddDays(-1)), Now).WindowsFor("kyiv", "GPV1.1", Today);

        Assert.Empty(windows);
    }

    [Fact]
    public void AQueueTheSourceDoesNotHold_HasNoLine()
    {
        var windows = Reader(Schedule(Now.AddHours(-1)), Now).WindowsFor("kyiv", "GPV9.9", Today);

        Assert.Empty(windows);
    }

    [Fact]
    public void ARegionNeverRead_HasNoLine()
    {
        Assert.Empty(Reader(null, Now).WindowsFor("kyiv", "GPV1.1", Today));
    }

    [Fact]
    public void JustAfterLocalMidnight_TodayIsTheKyivDate_NotTheUtcDate()
    {
        // 2026-11-13 22:30 UTC is 2026-11-14 00:30 in Kyiv: the day of the class is the 14th.
        var now = new DateTimeOffset(2026, 11, 13, 22, 30, 0, TimeSpan.Zero);

        var windows = Reader(Schedule(now.AddHours(-3)), now).WindowsFor("kyiv", "GPV1.1", Today);

        Assert.Equal([Evening], windows);
    }

    [Fact]
    public void AWindow_IsWrittenAsTimes()
    {
        Assert.Equal("18:00–20:00", Evening.ToString());
        Assert.Equal("23:30–24:00", new PowerOutageWindow(23 * 60 + 30, 24 * 60).ToString());
    }

    [Fact]
    public void ThePowerScheduleTypes_RaiseNoEvent_AndHandleNone()
    {
        var types = typeof(PowerOutageWindowReader).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(PowerOutageWindowReader).Namespace)
            .ToList();

        Assert.NotEmpty(types);
        Assert.DoesNotContain(types, t => t.Name.EndsWith("Event", StringComparison.Ordinal) || t.Name.Contains("Notification", StringComparison.Ordinal));
    }

    private sealed class FakeSnapshots(PowerRegionSchedule? held) : IPowerScheduleSnapshots
    {
        public PowerRegionSchedule? Get(string regionId) => held?.RegionId == regionId ? held : null;

        public void Set(PowerRegionSchedule schedule) => throw new NotSupportedException();
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

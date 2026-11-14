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
    public void TheQueuesOfARegion_AreOfferedInNumericOrder_NotTextOrder()
    {
        var schedule = new PowerRegionSchedule("kyiv", Now, new Dictionary<DateOnly, IReadOnlyDictionary<string, IReadOnlyList<PowerOutageWindow>>>(), ["GPV10.1", "GPV2.2", "GPV2.1", "GPV1.1"]);

        Assert.Equal(["GPV1.1", "GPV2.1", "GPV2.2", "GPV10.1"], Reader(schedule, Now).QueuesFor("kyiv"));
    }

    [Fact]
    public void ARegionWithNoSnapshot_OffersNoQueues_SoThereIsNoField()
    {
        Assert.Empty(Reader(null, Now).QueuesFor("kyiv"));
        Assert.Empty(Reader(Schedule(Now), Now).QueuesFor("odesa"));
    }

    [Theory]
    [InlineData(17, 0, 18, 30, true)]    // the class runs into the window
    [InlineData(19, 0, 20, 0, true)]     // inside it
    [InlineData(17, 0, 18, 0, false)]    // ends exactly when the outage starts
    [InlineData(20, 0, 21, 0, false)]    // starts exactly when it ends
    [InlineData(10, 0, 11, 0, false)]    // another part of the day
    [InlineData(18, 0, 20, 0, true)]     // the same span
    public void OnlyAWindowThatOverlapsTheClass_IsTheClassesConcern(int fromHour, int fromMinute, int toHour, int toMinute, bool overlaps)
    {
        // Kyiv is UTC+2 on 2026-11-14.
        var start = new DateTimeOffset(2026, 11, 14, fromHour - 2, fromMinute, 0, TimeSpan.Zero);
        var end = new DateTimeOffset(2026, 11, 14, toHour - 2, toMinute, 0, TimeSpan.Zero);

        var windows = Reader(Schedule(Now.AddHours(-1)), Now).WindowsDuring("kyiv", "GPV1.1", start, end);

        Assert.Equal(overlaps ? [Evening] : [], windows);
    }

    [Fact]
    public void AClassOnAnotherDay_HasNoWindows_EvenWhenItsTimeOverlaps()
    {
        var start = new DateTimeOffset(2026, 11, 15, 16, 0, 0, TimeSpan.Zero); // 18:00 Kyiv the NEXT day
        var end = start.AddHours(2);

        Assert.Empty(Reader(Schedule(Now.AddHours(-1)), Now).WindowsDuring("kyiv", "GPV1.1", start, end));
    }

    [Fact]
    public void ARegionIsOnlyReadForACityTheSourceHasAFileFor()
    {
        Assert.Equal("kyiv", PowerScheduleRegions.RegionOfCity("kyiv"));
        Assert.Equal("dnipro", PowerScheduleRegions.RegionOfCity("dnipro"));
        Assert.Equal("odesa", PowerScheduleRegions.RegionOfCity("odesa"));
        Assert.Null(PowerScheduleRegions.RegionOfCity("lviv"));
        Assert.Null(PowerScheduleRegions.RegionOfCity("kyiv-region"));
        Assert.Null(PowerScheduleRegions.RegionOfCity(null));
    }

    [Theory]
    [InlineData("GPV3.1", "3.1")]
    [InlineData("GPV10.2", "10.2")]
    [InlineData("3.1", "3.1")]
    public void AQueueIsLabelledWithoutTheSourcesPrefix(string key, string label)
    {
        Assert.Equal(label, PowerScheduleRegions.QueueLabel(key));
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

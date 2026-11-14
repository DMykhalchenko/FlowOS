// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Infrastructure.PowerSchedule;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Infrastructure.PowerSchedule;

// A real file, recorded 2026-11-14 (Fixtures/README.md): the synthetic cases in OutageDataUaParserTests prove the rules, this one proves
// the rules meet the shape the source really publishes.
public sealed class OutageDataUaRecordedFileTests
{
    private static string Recorded() =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "PowerSchedule", "Fixtures", "outage-data-ua-kyiv-region-2026-11-14.json"));

    [Fact]
    public void TheRecordedKyivRegionFile_IsRead()
    {
        var schedule = OutageDataUaParser.Parse(Recorded());

        Assert.NotNull(schedule);
        Assert.Equal("kyiv-region", schedule.RegionId);
        Assert.Equal(12, schedule.Queues.Count);
        Assert.Equal(new DateTimeOffset(2026, 11, 13, 19, 46, 0, TimeSpan.Zero), schedule.PublishedAt); // «13.11.2026 21:46» Kyiv
        Assert.Equal(new DateOnly(2026, 11, 14), Assert.Single(schedule.Days).Key);
    }

    [Fact]
    public void EveryQueueOfTheRecordedFile_IsUnderstood_AndItsWindowsAreOrderedInsideTheDay()
    {
        var day = Assert.Single(OutageDataUaParser.Parse(Recorded())!.Days).Value;

        Assert.Equal(12, day.Count);
        Assert.Contains(day.Values, windows => windows.Count > 0);
        foreach (var windows in day.Values)
        {
            var previousEnd = 0;
            foreach (var window in windows)
            {
                Assert.InRange(window.StartMinute, previousEnd, 24 * 60 - 1);
                Assert.InRange(window.EndMinute, window.StartMinute + 1, 24 * 60);
                previousEnd = window.EndMinute + 1; // a window never touches the next one: adjacent ones are merged
            }
        }
    }
}

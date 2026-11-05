using FlowOS.Web.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #9384 — a slow open of a surface is traced to its slowest awaited step, in whole milliseconds, in the order the steps ran.
public sealed class StepTimingsTests
{
    private sealed class ManualClock : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => 1_000;   // one tick is one millisecond
        public override long GetTimestamp() => _ticks;
        public void Advance(int milliseconds) => _ticks += milliseconds;
    }

    [Fact]
    public void ALapIsTheTimeSinceThePreviousLap_AndTheSlowestIsNamed()
    {
        var clock = new ManualClock();
        var timings = new StepTimings(clock);

        clock.Advance(12);
        timings.Lap("roles");
        clock.Advance(140);
        timings.Lap("facts");
        clock.Advance(3);
        timings.Lap("menu");

        Assert.Equal("roles=12 facts=140 menu=3", timings.Format());
        Assert.Equal("facts", timings.Slowest);
        Assert.Equal(155, timings.TotalMs);
    }

    // The control: it must be able to say «nothing yet» instead of naming a step it never saw.
    [Fact]
    public void BeforeTheFirstLap_ThereIsNoSlowestStep_AndNoText()
    {
        var timings = new StepTimings(new ManualClock());

        Assert.Equal("-", timings.Slowest);
        Assert.Equal(string.Empty, timings.Format());
        Assert.Empty(timings.Steps);
    }
}

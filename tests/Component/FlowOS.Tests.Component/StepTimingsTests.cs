using System.Diagnostics;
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

    // #9384 — with a source the load is a trace: a root, a child span per step named by its lap, and whatever another instrumentation (Npgsql) starts DURING a step nests under that step.
    [Fact]
    public void WithASource_EachStepIsAChildSpan_AndAnInnerSpanNestsUnderItsStep()
    {
        using var source = new ActivitySource("flowos.test.menu." + Guid.NewGuid().ToString("N"));
        var stopped = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = candidate => candidate.Name == source.Name,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = stopped.Add,
        };
        ActivitySource.AddActivityListener(listener);

        Activity? inner;
        using (var timings = new StepTimings(new ManualClock(), source, "launcher.load"))
        {
            inner = source.StartActivity("npgsql.command");   // started while the first step runs
            inner!.Stop();
            timings.Lap("roles");
            timings.Lap("facts");
        }

        var root = Assert.Single(stopped, a => a.DisplayName == "launcher.load");
        var roles = Assert.Single(stopped, a => a.DisplayName == "roles");
        var facts = Assert.Single(stopped, a => a.DisplayName == "facts");
        Assert.Equal(root.Id, roles.ParentId);
        Assert.Equal(root.Id, facts.ParentId);
        Assert.Equal(roles.Id, inner.ParentId);
    }

    // The control: a load nobody listens to starts no span and still reports its steps.
    [Fact]
    public void WithoutAListener_NoSpanIsStarted_AndTheStepsAreStillTimed()
    {
        using var source = new ActivitySource("flowos.test.menu.silent." + Guid.NewGuid().ToString("N"));
        var clock = new ManualClock();

        using var timings = new StepTimings(clock, source, "launcher.load");
        clock.Advance(7);
        timings.Lap("roles");

        Assert.Equal("roles=7", timings.Format());
        Assert.False(source.HasListeners());
    }
}

using System.Diagnostics.Metrics;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Infrastructure.Workers;

public sealed class WorkerHeartbeatRegistryTests
{
    private static readonly DateTimeOffset Start = new(2026, 8, 12, 9, 0, 0, TimeSpan.Zero);

    private static readonly WorkerHeartbeatRegistration Registration = new(
        typeof(WorkerHeartbeatRegistryTests), "outbox-drain", TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(2));

    [Fact]
    public void AnUnknownWorkerNameThrowsRatherThanBeingSilentlyDropped()
    {
        // Left as a no-op, a drifted name produces exactly the failure this primitive exists to remove: a
        // worker running normally while its health check calls it permanently stale, with nothing to point at.
        var registry = Build(out _);

        var ex = Assert.Throws<InvalidOperationException>(() => registry.RecordSuccess("not-registered"));
        Assert.Contains("workers.unregistered_heartbeat", ex.Message);
    }

    [Fact]
    public void TicksAreCounted_AndFailuresCountedSeparately()
    {
        var registry = Build(out var clock);
        registry.Start(Registration);

        registry.RecordSuccess(Registration.Name);
        clock.UtcNow = Start + TimeSpan.FromSeconds(5);
        registry.RecordFailure(Registration.Name, "boom");
        clock.UtcNow = Start + TimeSpan.FromSeconds(10);
        registry.RecordSuccess(Registration.Name);

        var heartbeat = registry.Get(Registration.Name)!;
        Assert.Equal(3, heartbeat.TotalTicks);
        Assert.Equal(1, heartbeat.FailedTicks);
        Assert.Equal(Start + TimeSpan.FromSeconds(10), heartbeat.LastSuccessUtc);
        // A success clears the stale error, so a recovered worker does not read as broken forever.
        Assert.Null(heartbeat.LastError);
    }

    [Fact]
    public void SilenceIsMeasuredFromHostStartUntilTheFirstTick()
    {
        var registry = Build(out _);
        registry.Start(Registration);

        var heartbeat = registry.Get(Registration.Name)!;
        Assert.Equal(TimeSpan.FromMinutes(1), heartbeat.SilenceFor(Start + TimeSpan.FromMinutes(1)));
        Assert.False(heartbeat.IsStale(Start + TimeSpan.FromMinutes(1)));
        Assert.True(heartbeat.IsStale(Start + TimeSpan.FromMinutes(3)));
    }

    [Fact]
    public void TheMeterIsNamedSoObservabilityExtensionsCanSubscribeToIt()
    {
        // ObservabilityExtensions adds this exact name to the OTel metrics pipeline; a rename that only
        // touched one side would leave the gauges collected by nobody, silently.
        //
        // MeterListener.InstrumentPublished fires process-wide for every Meter named MeterName, on
        // whatever thread published it — including a WorkerHeartbeatRegistry another test builds in a
        // parallel collection. Filtering on name alone let that other test's callback append to this
        // test's plain List while this test's own assertions enumerated it ("Collection was modified
        // during enumeration", #3958). TestMeterFactory stamps each Meter's Scope with the factory
        // instance that created it, so filtering on scope as well keeps this listener deaf to every
        // meter but the one this test built.
        var factory = new TestMeterFactory();
        var collected = new List<string>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == WorkerHeartbeatRegistry.MeterName && ReferenceEquals(instrument.Meter.Scope, factory))
                collected.Add(instrument.Name);
        };
        listener.Start();

        _ = new WorkerHeartbeatRegistry(new FakeTimeProvider(Start), factory);

        Assert.Contains("flowos.worker.silence", collected);
        Assert.Contains("flowos.worker.stale", collected);
        Assert.Contains("flowos.worker.ticks", collected);
    }

    [Fact]
    public void RegisteringTheSameWorkerTwiceNamesIt()
    {
        // A double registration also adds the hosted service twice, so two instances would sweep
        // concurrently. ToDictionary's own "An item with the same key has already been added" names neither
        // call site, and it surfaces as a container-build failure with no worker in the message.
        var registry = Build(out _);

        var ex = Assert.Throws<InvalidOperationException>(
            () => new WorkerHeartbeatContext(registry, [Registration, Registration]));

        Assert.Contains("workers.duplicate_heartbeat_registration", ex.Message);
        Assert.Contains(nameof(WorkerHeartbeatRegistryTests), ex.Message);
    }

    private static WorkerHeartbeatRegistry Build(out FakeTimeProvider clock)
    {
        clock = new FakeTimeProvider(Start);
        return new WorkerHeartbeatRegistry(clock, new TestMeterFactory());
    }
}

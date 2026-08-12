using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Infrastructure.Workers;

/// <summary>
/// #3948 — the point of the check is that it can answer NO. A liveness check that only ever reports
/// healthy is indistinguishable from no check at all, and that indistinguishability is the entire defect
/// this work exists to remove: on staging the payments table held two Pending rows and none had ever
/// reached Expired, so there was no evidence PaymentExpiryWorker had fired even once — and absence of an
/// error was indistinguishable from an inert worker.
/// </summary>
public sealed class WorkerHeartbeatHealthCheckTests
{
    private static readonly DateTimeOffset Start = new(2026, 8, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    private static readonly WorkerHeartbeatRegistration Registration = new(
        typeof(WorkerHeartbeatHealthCheckTests),
        "payments-expiry",
        Interval,
        WorkerHeartbeatServiceCollectionExtensions.StalenessThresholdFor(
            Interval, WorkerHeartbeatServiceCollectionExtensions.DefaultStalenessFactor));

    [Fact]
    public async Task ReportsUnhealthy_WhenTheWorkerStopsTicking()
    {
        var probe = new Probe();
        probe.Registry.Start(Registration);
        probe.Registry.RecordSuccess(Registration.Name);

        var beforeThreshold = await probe.AtAsync(Start + Registration.StalenessThreshold);
        var afterThreshold = await probe.AtAsync(Start + Registration.StalenessThreshold + TimeSpan.FromSeconds(1));

        Assert.Equal(HealthStatus.Healthy, beforeThreshold.Status);
        Assert.Equal(HealthStatus.Unhealthy, afterThreshold.Status);
        Assert.Contains("has not ticked", afterThreshold.Description);
    }

    [Fact]
    public async Task ReportsUnhealthy_WhenTheWorkerNeverTicksAtAll()
    {
        // The staging case: the worker starts, the health check exists, and nothing ever sweeps. Judged
        // against host start, so "never ran" cannot hide behind "no last-run timestamp to compare".
        var probe = new Probe();
        probe.Registry.Start(Registration);

        Assert.Equal(HealthStatus.Healthy, (await probe.AtAsync(Start + Interval)).Status);
        Assert.Equal(HealthStatus.Unhealthy,
            (await probe.AtAsync(Start + Registration.StalenessThreshold * 2)).Status);
    }

    [Fact]
    public async Task ReportsUnhealthy_WhenTheWorkerWasNeverStarted()
    {
        // The registration is composition-time and the entry is created by the worker's StartAsync. A
        // worker that was never constructed therefore leaves no entry — which must read as a failure and
        // not as silence.
        var result = await new Probe().AtAsync(Start);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Contains("never started", result.Description);
    }

    [Fact]
    public async Task ReportsDegraded_WhenTicksContinueButTheLastOneFailed()
    {
        var probe = new Probe();
        probe.Registry.Start(Registration);
        probe.Registry.RecordFailure(Registration.Name, "payments-db unreachable");

        var result = await probe.AtAsync(Start + Interval);

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains("payments-db unreachable", result.Description);
    }

    [Fact]
    public async Task ReportsHealthy_AgainOnceTheWorkerResumes()
    {
        var probe = new Probe();
        probe.Registry.Start(Registration);
        var stale = Start + Registration.StalenessThreshold * 2;
        Assert.Equal(HealthStatus.Unhealthy, (await probe.AtAsync(stale)).Status);

        probe.Clock.UtcNow = stale;
        probe.Registry.RecordSuccess(Registration.Name);

        Assert.Equal(HealthStatus.Healthy, (await probe.AtAsync(stale)).Status);
    }

    [Fact]
    public void StalenessThresholdScalesWithTheWorkersOwnInterval()
    {
        // The five-second outbox drain and the six-hour cleanup cannot share a threshold: three intervals
        // of one is fifteen seconds, of the other eighteen hours.
        var fast = WorkerHeartbeatServiceCollectionExtensions.StalenessThresholdFor(
            TimeSpan.FromSeconds(5), WorkerHeartbeatServiceCollectionExtensions.DefaultStalenessFactor);
        var slow = WorkerHeartbeatServiceCollectionExtensions.StalenessThresholdFor(
            TimeSpan.FromHours(6), WorkerHeartbeatServiceCollectionExtensions.DefaultStalenessFactor);

        // The fast worker is still found dead in minutes, not hours — the grace absorbs one long tick, it
        // does not turn a 5-second cadence into a daily one.
        Assert.True(fast < TimeSpan.FromMinutes(10), $"fast threshold was {fast}");
        Assert.True(slow > TimeSpan.FromHours(17), $"slow threshold was {slow}");
        Assert.True(slow > fast * 100, "the threshold must scale with the interval, not sit near a constant");
    }

    private sealed class Probe
    {
        public Probe()
        {
            Clock = new FakeTimeProvider(Start);
            Registry = new WorkerHeartbeatRegistry(Clock, new TestMeterFactory());
            Check = new WorkerHeartbeatHealthCheck(Registration, Registry, Clock);
        }

        public FakeTimeProvider Clock { get; }

        public WorkerHeartbeatRegistry Registry { get; }

        private WorkerHeartbeatHealthCheck Check { get; }

        /// <summary>Drives the real <c>CheckHealthAsync</c> entry point, with the clock moved to <paramref name="nowUtc"/>.</summary>
        public async Task<HealthCheckResult> AtAsync(DateTimeOffset nowUtc)
        {
            var previous = Clock.UtcNow;
            Clock.UtcNow = nowUtc;
            var result = await Check.CheckHealthAsync(
                new HealthCheckContext(), CancellationToken.None);
            Clock.UtcNow = previous;
            return result;
        }
    }
}

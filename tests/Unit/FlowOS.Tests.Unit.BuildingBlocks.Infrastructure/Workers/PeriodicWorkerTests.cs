using System.Diagnostics;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Infrastructure.Workers;

/// <summary>
/// The heartbeat is stamped by the base class, not by each worker's body — so "every worker reports" is a
/// property of deriving from <see cref="PeriodicWorker"/> rather than of thirteen authors each remembering
/// a line. These tests hold the base class to that.
/// </summary>
public sealed class PeriodicWorkerTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(20);

    [Fact]
    public async Task StartingTheWorkerRegistersItBeforeAnyTick()
    {
        var (registry, worker) = Build(_ => Task.CompletedTask);

        await ((IHostedService)worker).StartAsync(CancellationToken.None);

        var heartbeat = registry.Get("test-worker");
        Assert.NotNull(heartbeat);
        Assert.Equal(Interval, heartbeat.Interval);

        await ((IHostedService)worker).StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task ASuccessfulTickIsRecorded()
    {
        var ticked = new TaskCompletionSource();
        var (registry, worker) = Build(_ =>
        {
            ticked.TrySetResult();
            return Task.CompletedTask;
        });

        await ((IHostedService)worker).StartAsync(CancellationToken.None);
        await ticked.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await ((IHostedService)worker).StopAsync(CancellationToken.None);

        var heartbeat = registry.Get("test-worker")!;
        Assert.True(heartbeat.TotalTicks > 0);
        Assert.Equal(WorkerTickOutcome.Succeeded, heartbeat.LastOutcome);
        Assert.NotNull(heartbeat.LastSuccessUtc);
    }

    [Fact]
    public async Task AThrowingTickIsRecordedAsAFailureAndTheLoopSurvives()
    {
        // A worker that swallows its own exceptions and keeps looping looks, from outside, exactly like one
        // that stopped. Recording the failure is what separates the two.
        var attempts = 0;
        var twice = new TaskCompletionSource();
        var (registry, worker) = Build(_ =>
        {
            if (Interlocked.Increment(ref attempts) >= 2)
                twice.TrySetResult();
            throw new InvalidOperationException("test.tick_failed");
        });

        await ((IHostedService)worker).StartAsync(CancellationToken.None);
        await twice.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await ((IHostedService)worker).StopAsync(CancellationToken.None);

        var heartbeat = registry.Get("test-worker")!;
        Assert.Equal(WorkerTickOutcome.Failed, heartbeat.LastOutcome);
        Assert.Equal("test.tick_failed", heartbeat.LastError);
        Assert.Null(heartbeat.LastSuccessUtc);
        Assert.True(heartbeat.FailedTicks >= 2);
    }

    [Fact]
    public async Task AWorkerThatOptsOutOfRunOnStartDoesNotTickImmediately()
    {
        var ticks = 0;
        var (_, worker) = Build(_ =>
        {
            Interlocked.Increment(ref ticks);
            return Task.CompletedTask;
        }, runOnStart: false, interval: TimeSpan.FromMinutes(10));

        await ((IHostedService)worker).StartAsync(CancellationToken.None);
        await Task.Delay(50);
        await ((IHostedService)worker).StopAsync(CancellationToken.None);

        Assert.Equal(0, ticks);
    }

    [Fact]
    public async Task AfterTickPacingKeepsAnIdleGapThatFixedScheduleDoesNot()
    {
        // Both halves run, so the assertion has its own control: without the FixedSchedule measurement,
        // "the gap was ≥150ms" would also pass for a build where pacing did nothing and the timer simply
        // happened to be slow.
        var afterTickGap = await MeasureGapBetweenTicksAsync(WorkerPacing.AfterTick);
        var fixedScheduleGap = await MeasureGapBetweenTicksAsync(WorkerPacing.FixedSchedule);

        Assert.True(afterTickGap >= TimeSpan.FromMilliseconds(150),
            $"AfterTick must idle for its interval after the tick, but the gap was {afterTickGap.TotalMilliseconds}ms.");
        Assert.True(fixedScheduleGap < TimeSpan.FromMilliseconds(150),
            $"FixedSchedule must catch up on an overrunning tick, but the gap was {fixedScheduleGap.TotalMilliseconds}ms.");
    }

    // #7839 — the idle gap of an AfterTick worker is a hook (DelayAsync): a worker whose work can ARRIVE (the outbox drain)
    // returns from it early. The control is the default: with the SAME ten-minute interval and no override, the worker
    // ticks once and then waits, so «ticked again soon» can only be the override's doing.
    [Fact]
    public async Task AnAfterTickWorker_MayEndItsIdleGapEarly_ThroughTheDelayHook()
    {
        var woken = 0;
        var tickedFourTimes = new TaskCompletionSource();
        var ticks = 0;
        var (_, worker) = Build(
            _ =>
            {
                if (Interlocked.Increment(ref ticks) >= 4)
                    tickedFourTimes.TrySetResult();
                return Task.CompletedTask;
            },
            interval: TimeSpan.FromMinutes(10),
            pacing: WorkerPacing.AfterTick,
            // A real hook waits for a wake or for the token, and so yields; one that returned an already-completed task
            // would make the worker loop without ever giving the thread back, and StartAsync would never return.
            delay: async (_, ct) =>
            {
                Interlocked.Increment(ref woken);
                await Task.Delay(5, ct);
            });

        await ((IHostedService)worker).StartAsync(CancellationToken.None);
        await tickedFourTimes.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await ((IHostedService)worker).StopAsync(CancellationToken.None);

        Assert.True(Volatile.Read(ref woken) >= 3);
    }

    [Fact]
    public async Task WithoutTheDelayHook_AnAfterTickWorkerWaitsOutItsWholeInterval()
    {
        var ticks = 0;
        var (_, worker) = Build(
            _ =>
            {
                Interlocked.Increment(ref ticks);
                return Task.CompletedTask;
            },
            interval: TimeSpan.FromMinutes(10),
            pacing: WorkerPacing.AfterTick);

        await ((IHostedService)worker).StartAsync(CancellationToken.None);
        await Task.Delay(300);
        await ((IHostedService)worker).StopAsync(CancellationToken.None);

        Assert.Equal(1, ticks);
    }

    // A fixed-schedule worker is paced by a timer and never asks the hook — the hook is for the idle gap only.
    [Fact]
    public async Task AFixedScheduleWorker_NeverCallsTheDelayHook()
    {
        var calls = 0;
        var twice = new TaskCompletionSource();
        var ticks = 0;
        var (_, worker) = Build(
            _ =>
            {
                if (Interlocked.Increment(ref ticks) >= 2)
                    twice.TrySetResult();
                return Task.CompletedTask;
            },
            pacing: WorkerPacing.FixedSchedule,
            delay: async (_, ct) =>
            {
                Interlocked.Increment(ref calls);
                await Task.Delay(5, ct);
            });

        await ((IHostedService)worker).StartAsync(CancellationToken.None);
        await twice.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await ((IHostedService)worker).StopAsync(CancellationToken.None);

        Assert.Equal(0, calls);
    }

    /// <summary>
    /// Runs a worker whose tick overruns its interval (200 ms cadence, 600 ms of work) and returns the gap
    /// between the first tick ENDING and the second one STARTING — the quantity the two pacings disagree on.
    /// </summary>
    private static async Task<TimeSpan> MeasureGapBetweenTicksAsync(WorkerPacing pacing)
    {
        var interval = TimeSpan.FromMilliseconds(200);
        var work = TimeSpan.FromMilliseconds(600);
        var starts = new List<long>();
        var ends = new List<long>();
        var secondTick = new TaskCompletionSource();

        var (_, worker) = Build(
            async ct =>
            {
                lock (starts) starts.Add(Stopwatch.GetTimestamp());
                await Task.Delay(work, ct);
                lock (ends) ends.Add(Stopwatch.GetTimestamp());
                lock (starts)
                {
                    if (starts.Count >= 2) secondTick.TrySetResult();
                }
            },
            interval: interval,
            pacing: pacing);

        await ((IHostedService)worker).StartAsync(CancellationToken.None);
        await secondTick.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await ((IHostedService)worker).StopAsync(CancellationToken.None);

        return Stopwatch.GetElapsedTime(ends[0], starts[1]);
    }

    private static (WorkerHeartbeatRegistry Registry, TestWorker Worker) Build(
        Func<CancellationToken, Task> tick,
        bool runOnStart = true,
        TimeSpan? interval = null,
        WorkerPacing pacing = WorkerPacing.FixedSchedule,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        var resolved = interval ?? Interval;
        var registration = new WorkerHeartbeatRegistration(
            typeof(TestWorker),
            "test-worker",
            resolved,
            WorkerHeartbeatServiceCollectionExtensions.StalenessThresholdFor(
                resolved, WorkerHeartbeatServiceCollectionExtensions.DefaultStalenessFactor));

        var registry = new WorkerHeartbeatRegistry(TimeProvider.System, new TestMeterFactory());
        var context = new WorkerHeartbeatContext(registry, [registration]);
        return (registry, new TestWorker(context, tick, runOnStart, pacing, delay));
    }

    private sealed class TestWorker : PeriodicWorker
    {
        private readonly Func<CancellationToken, Task> _tick;
        private readonly bool _runOnStart;
        private readonly WorkerPacing _pacing;
        private readonly Func<TimeSpan, CancellationToken, Task>? _delay;

        public TestWorker(
            WorkerHeartbeatContext heartbeat,
            Func<CancellationToken, Task> tick,
            bool runOnStart,
            WorkerPacing pacing,
            Func<TimeSpan, CancellationToken, Task>? delay)
            : base(heartbeat, NullLogger<TestWorker>.Instance)
        {
            _tick = tick;
            _runOnStart = runOnStart;
            _pacing = pacing;
            _delay = delay;
        }

        protected override Task DelayAsync(TimeSpan interval, CancellationToken cancellationToken) =>
            _delay is null ? base.DelayAsync(interval, cancellationToken) : _delay(interval, cancellationToken);

        protected override bool RunOnStart => _runOnStart;

        protected override WorkerPacing Pacing => _pacing;

        protected override Task ExecuteTickAsync(CancellationToken cancellationToken) => _tick(cancellationToken);
    }
}

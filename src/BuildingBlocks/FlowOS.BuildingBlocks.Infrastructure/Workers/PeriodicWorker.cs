// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FlowOS.BuildingBlocks.Infrastructure.Workers;

/// <summary>
/// Base class for every periodic background worker: it owns the timer loop and stamps a heartbeat on
/// each tick, so liveness is a property of being a worker rather than something each worker remembers
/// to report.
/// <para>
/// A worker that swallows its own exceptions and keeps looping is indistinguishable, from outside,
/// from one that has stopped — which is why the tick outcome is recorded here, on both paths, and not
/// left to the body.
/// </para>
/// </summary>
public abstract class PeriodicWorker : BackgroundService
{
    private readonly WorkerHeartbeatContext _heartbeat;
    private readonly ILogger _logger;

    protected PeriodicWorker(WorkerHeartbeatContext heartbeat, ILogger logger)
    {
        _heartbeat = heartbeat;
        _logger = logger;
        Registration = heartbeat.For(GetType());
    }

    protected WorkerHeartbeatRegistration Registration { get; }

    protected TimeSpan Interval => Registration.Interval;

    /// <summary>
    /// Whether the first tick runs at host start or one interval later. Each worker keeps the cadence
    /// it had before the heartbeat existed — a sweeper moved from delayed-first to immediate-first
    /// would change which rows it finds on a deploy.
    /// </summary>
    protected virtual bool RunOnStart => true;

    /// <summary>
    /// How this worker's interval is measured. Each worker keeps what it had before the heartbeat existed:
    /// a loop that ended in <c>Task.Delay(interval)</c> guaranteed an idle gap after every cycle, and
    /// silently converting it to a fixed schedule would let an overrunning cycle repeat with no pause —
    /// against the Telegram Bot API, that is a rate limit rather than a tidiness question.
    /// </summary>
    protected virtual WorkerPacing Pacing => WorkerPacing.FixedSchedule;

    protected abstract Task ExecuteTickAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The idle gap of a <see cref="WorkerPacing.AfterTick"/> worker. It is a plain delay by default; a worker whose work can
    /// ARRIVE (the outbox drain, woken by a NOTIFY — #7839) overrides it to return earlier. It must still return when the
    /// interval has passed: the interval is what keeps a worker alive when the thing that would wake it never comes, and what
    /// the heartbeat's staleness threshold is measured against. A fixed-schedule worker is not affected.
    /// <para>
    /// An override must actually wait, and must honour <paramref name="cancellationToken"/>: one that returns an
    /// already-completed task makes the loop spin without ever yielding the thread (and <c>StartAsync</c> never returns),
    /// and one that ignores the token cannot be stopped.
    /// </para>
    /// </summary>
    protected virtual Task DelayAsync(TimeSpan interval, CancellationToken cancellationToken) =>
        Task.Delay(interval, cancellationToken);

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        // Anchored here rather than in a separate startup service so the staleness clock cannot depend
        // on hosted-service registration order.
        _heartbeat.Registry.Start(Registration);
        return base.StartAsync(cancellationToken);
    }

    protected sealed override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = Pacing == WorkerPacing.FixedSchedule ? new PeriodicTimer(Interval) : null;

        if (RunOnStart)
            await TickAsync(stoppingToken).ConfigureAwait(false);

        while (await WaitForNextTickAsync(timer, stoppingToken).ConfigureAwait(false))
            await TickAsync(stoppingToken).ConfigureAwait(false);
    }

    private async Task<bool> WaitForNextTickAsync(PeriodicTimer? timer, CancellationToken stoppingToken)
    {
        try
        {
            if (timer is null)
            {
                await DelayAsync(Interval, stoppingToken).ConfigureAwait(false);
                return true;
            }

            return await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task TickAsync(CancellationToken stoppingToken)
    {
        try
        {
            await ExecuteTickAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown, not a failed sweep: recording it would leave the last heartbeat of every
            // worker permanently marked failed across a restart.
            return;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Worker {Worker} tick failed", Registration.Name);
            _heartbeat.Registry.RecordFailure(Registration.Name, ex.Message);
            return;
        }

        _heartbeat.Registry.RecordSuccess(Registration.Name);
    }
}

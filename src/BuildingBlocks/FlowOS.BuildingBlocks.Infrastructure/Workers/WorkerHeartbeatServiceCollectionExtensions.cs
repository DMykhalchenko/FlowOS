// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace FlowOS.BuildingBlocks.Infrastructure.Workers;

public static class WorkerHeartbeatServiceCollectionExtensions
{
    /// <summary>
    /// A worker is judged silent after this many of its own intervals. Intervals in this codebase span
    /// five seconds to six hours, so one shared constant would be either useless at the short end or
    /// blind at the long one — the threshold has to be a multiple of the worker's own cadence.
    /// </summary>
    public const double DefaultStalenessFactor = 3.0;

    /// <summary>
    /// Absorbs the DURATION OF ONE TICK, which the interval says nothing about.
    /// <para>
    /// A heartbeat is stamped when a tick completes, so a worker in the middle of a long-but-healthy tick
    /// is silent by this measure. The fast workers are exactly the ones where that bites: three intervals
    /// of the 5s outbox drain is fifteen seconds, while one drain dispatches up to 100 events to handlers
    /// that write rows and send notifications — after the backlog the drain exists to clear, that tick can
    /// take longer than fifteen seconds, and the worker would be called dead while doing its most important
    /// work. Five minutes is far longer than any tick in this codebase is expected to run, and still finds
    /// a stopped worker within minutes.
    /// </para>
    /// </summary>
    private static readonly TimeSpan StalenessGrace = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Registers a periodic worker as a hosted service together with the liveness surfaces that make it
    /// observable: a heartbeat entry, a <c>/health/deep</c> check named <c>worker:&lt;name&gt;</c>, and
    /// the <c>FlowOS.Workers</c> meter's gauges and counter.
    /// <para>
    /// Use this instead of <c>AddHostedService</c> for anything that loops on a timer —
    /// <c>WorkerHeartbeatCoverageGuardTests</c> fails the build otherwise.
    /// </para>
    /// </summary>
    public static IServiceCollection AddHeartbeatWorker<TWorker>(
        this IServiceCollection services,
        string name,
        TimeSpan interval,
        double stalenessFactor = DefaultStalenessFactor)
        where TWorker : PeriodicWorker
        => services.AddHeartbeatWorker<TWorker>(name, _ => interval, stalenessFactor);

    /// <param name="interval">
    /// Resolved from the provider so a worker whose cadence comes from configuration
    /// (<c>ClassLifecycleOptions.PollInterval</c>) declares the interval it will actually run at,
    /// rather than the default it would have run at.
    /// </param>
    public static IServiceCollection AddHeartbeatWorker<TWorker>(
        this IServiceCollection services,
        string name,
        Func<IServiceProvider, TimeSpan> interval,
        double stalenessFactor = DefaultStalenessFactor)
        where TWorker : PeriodicWorker
    {
        services.AddWorkerHeartbeats();

        services.AddSingleton(sp =>
        {
            var resolved = interval(sp);
            return new WorkerHeartbeatRegistration(
                typeof(TWorker),
                name,
                resolved,
                StalenessThresholdFor(resolved, stalenessFactor));
        });

        services.AddHealthChecks().Add(new HealthCheckRegistration(
            $"worker:{name}",
            sp => new WorkerHeartbeatHealthCheck(
                sp.GetRequiredService<WorkerHeartbeatContext>().For(typeof(TWorker)),
                sp.GetRequiredService<IWorkerHeartbeatRegistry>(),
                sp.GetRequiredService<TimeProvider>()),
            failureStatus: HealthStatus.Unhealthy,
            tags: ["deep", "worker"]));

        services.AddHostedService<TWorker>();

        return services;
    }

    /// <summary>Idempotent — every <see cref="AddHeartbeatWorker{TWorker}(IServiceCollection, string, TimeSpan, double)"/> call makes it.</summary>
    public static IServiceCollection AddWorkerHeartbeats(this IServiceCollection services)
    {
        services.AddMetrics();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IWorkerHeartbeatRegistry, WorkerHeartbeatRegistry>();
        services.TryAddSingleton<WorkerHeartbeatContext>();
        return services;
    }

    public static TimeSpan StalenessThresholdFor(TimeSpan interval, double factor)
        => interval * factor + StalenessGrace;
}

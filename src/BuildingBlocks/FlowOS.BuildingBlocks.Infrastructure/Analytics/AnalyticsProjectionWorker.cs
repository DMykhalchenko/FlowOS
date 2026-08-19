// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.BuildingBlocks.Infrastructure.Analytics;

// Ticks the projection. Deliberately thin, same shape as OutboxDrainWorker: everything worth asserting
// lives in AnalyticsProjector, which a test can run once and inspect.
//
// A projector that dies takes every dashboard quiet with it, and quiet looks exactly like "nothing
// happened" rather than "the worker is dead" — the same failure PeriodicWorker's heartbeat exists to
// answer (worker:analytics-projection on /health/deep, #3948).
public sealed class AnalyticsProjectionWorker : PeriodicWorker
{
    public static readonly TimeSpan ProjectionInterval = TimeSpan.FromSeconds(15);

    private const int BatchSize = 200;

    private readonly IServiceScopeFactory _scopes;

    public AnalyticsProjectionWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopes,
        ILogger<AnalyticsProjectionWorker> logger)
        : base(heartbeat, logger)
    {
        _scopes = scopes;
    }

    protected override WorkerPacing Pacing => WorkerPacing.AfterTick;

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        var projector = scope.ServiceProvider.GetRequiredService<AnalyticsProjector>();
        await projector.ProjectAsync(BatchSize, cancellationToken).ConfigureAwait(false);
    }
}

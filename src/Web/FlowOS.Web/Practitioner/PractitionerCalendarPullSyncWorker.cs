// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Practitioner;

// #4435 — the clock. A thin timer around PractitionerCalendarPullSyncJob: every 15 minutes (Q3-resolved
// MVP cadence — near-real-time feel without exceeding Google Calendar API quota) it opens a fresh child
// scope (a hosted service, no circuit to share) and runs one pull-sync pass. Mirrors ClassLifecycleService
// (#3142), the precedent for a Web-hosted, multi-module periodic worker.
internal sealed class PractitionerCalendarPullSyncWorker : PeriodicWorker
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PractitionerCalendarPullSyncWorker> _logger;

    public PractitionerCalendarPullSyncWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<PractitionerCalendarPullSyncWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var job = scope.ServiceProvider.GetRequiredService<PractitionerCalendarPullSyncJob>();
        var synced = await job.RunAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (synced > 0)
            _logger.LogInformation("PractitionerCalendarPullSync: synced {Count} integration(s) this run.", synced);
    }
}

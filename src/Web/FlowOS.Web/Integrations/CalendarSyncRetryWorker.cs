// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Integrations;

// #4439 — the clock. A thin timer around CalendarSyncRetryJob, mirroring
// PractitionerCalendarPullSyncWorker (#4435). Five minutes matches the shortest backoff delay
// TenantCalendarSyncRecord.MarkFailed schedules (attempt 1's 5-minute wait) — any slower and the first
// retry would always miss its own due time by up to one interval; any faster buys nothing since no
// record can become eligible sooner than that.
internal sealed class CalendarSyncRetryWorker : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<CalendarSyncRetryWorker> _logger;

    public CalendarSyncRetryWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<CalendarSyncRetryWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var job = scope.ServiceProvider.GetRequiredService<CalendarSyncRetryJob>();
        var retried = await job.RunAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (retried > 0)
            _logger.LogInformation("CalendarSyncRetry: re-drove {Count} record(s) this run.", retried);
    }
}

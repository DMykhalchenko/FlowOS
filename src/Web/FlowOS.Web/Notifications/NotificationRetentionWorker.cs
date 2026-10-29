// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Notifications.Application.Commands;

namespace FlowOS.Web.Notifications;

// #8685 — the clock around PurgeExpiredNotificationsHandler. A notification row keeps names, notes and recipient pointers; without a sweep
// nothing would ever delete one. A background job, not "when someone next looks": nobody opens a year-old delivery log.
internal sealed class NotificationRetentionWorker : PeriodicWorker
{
    // Retention is counted in months, so an hourly sweep is already far finer than the deadline it serves.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<NotificationRetentionWorker> _logger;

    public NotificationRetentionWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<NotificationRetentionWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    // A throwing sweep must not kill the worker; the work is idempotent, a deleted row is not found again.
    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var purge = scope.ServiceProvider.GetRequiredService<PurgeExpiredNotificationsHandler>();
        var deleted = await purge
            .HandleAsync(new PurgeExpiredNotificationsCommand(_timeProvider.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);

        if (deleted > 0)
            _logger.LogInformation("NotificationRetention: deleted {Count} notification(s) past retention this sweep.", deleted);
    }
}

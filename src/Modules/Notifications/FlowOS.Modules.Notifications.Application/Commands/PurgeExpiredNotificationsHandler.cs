// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed class PurgeExpiredNotificationsHandler
{
    public const int RetentionMonths = 12;
    private const int BatchSize = 500;

    private readonly INotificationErasureStore _notifications;

    public PurgeExpiredNotificationsHandler(INotificationErasureStore notifications) => _notifications = notifications;

    // A row older than the retention period is deleted, not anonymised: by then its only use, delivery debugging, is over. Bounded batches,
    // oldest first; returns how many went. Idempotent: a deleted row is not found again.
    public async Task<int> HandleAsync(PurgeExpiredNotificationsCommand command, CancellationToken cancellationToken)
    {
        var cutoff = command.NowUtc.AddMonths(-RetentionMonths);
        var total = 0;

        while (true)
        {
            var deleted = await _notifications.DeleteRequestedBeforeAsync(cutoff, BatchSize, cancellationToken).ConfigureAwait(false);
            total += deleted;
            if (deleted < BatchSize)
                return total;
        }
    }
}

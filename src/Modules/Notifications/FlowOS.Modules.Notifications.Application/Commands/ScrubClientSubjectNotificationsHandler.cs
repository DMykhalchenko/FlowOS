// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed class ScrubClientSubjectNotificationsHandler
{
    private const int BatchSize = 500;

    private readonly INotificationErasureStore _notifications;

    public ScrubClientSubjectNotificationsHandler(INotificationErasureStore notifications) => _notifications = notifications;

    // Idempotent under at-least-once delivery (ADR-0015): a scrubbed row no longer carries the subject key, so a redelivery finds nothing.
    // Each batch is saved before the next is read; the loop ends on an empty batch or one in which nothing changed.
    public async Task HandleAsync(ScrubClientSubjectNotificationsCommand command, CancellationToken cancellationToken)
    {
        while (true)
        {
            var batch = await _notifications
                .GetBySubjectClientAsync(command.TenantId, command.ClientId, BatchSize, cancellationToken).ConfigureAwait(false);
            if (batch.Count == 0)
                return;

            var changed = batch.Count(n => n.ScrubSubject(command.ClientId));
            await _notifications.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            if (changed == 0)
                return;
        }
    }
}

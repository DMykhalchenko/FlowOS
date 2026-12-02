// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.PlatformAdmin;

public sealed class OperatorNotificationActionHandler
{
    private readonly IPlatformAdminNotificationRepository _notifications;
    private readonly TimeProvider _clock;

    public OperatorNotificationActionHandler(IPlatformAdminNotificationRepository notifications, TimeProvider clock)
    {
        _notifications = notifications;
        _clock = clock;
    }

    public async Task HandleAsync(OperatorNotificationActionCommand command, CancellationToken cancellationToken)
    {
        var notification = await _notifications
            .FindForOperatorAsync(new NotificationId(command.NotificationId), cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException("notification.not_found");

        var now = _clock.GetUtcNow();
        switch (command.Action)
        {
            case OperatorNotificationAction.RetryNow:
                notification.RetryByOperator(command.OperatorId, command.Reason, now);
                break;
            case OperatorNotificationAction.Discard:
                notification.DiscardByOperator(command.OperatorId, command.Reason, now);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(command), command.Action, null);
        }

        await _notifications.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

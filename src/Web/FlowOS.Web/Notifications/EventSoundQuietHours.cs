// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications;

internal sealed class EventSoundQuietHours(INotificationsAdminClient notifications) : IEventSoundQuietHours
{
    public async Task<bool> IsQuietAsync(Guid actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var result = await notifications.GetQuietHoursAsync(actorId, "UTC", cancellationToken);
        if (result.Kind != NotificationsAdminResultKind.Success || result.Value is not { IsEnabled: true } hours)
            return false;

        return QuietHoursWindow.Create(hours.Start, hours.End, hours.TimeZoneId).Contains(now);
    }
}

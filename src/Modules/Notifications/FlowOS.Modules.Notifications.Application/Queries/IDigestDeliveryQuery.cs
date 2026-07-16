using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

// The digest worker's read (#2862): the digest-flagged notifications on a channel whose batch time has
// arrived. A dedicated interface (not a new method on INotificationRepository) so the many INotificationRepository
// fakes are untouched — only the digest worker depends on this.
public interface IDigestDeliveryQuery
{
    Task<IReadOnlyList<NotificationRequest>> GetDueAsync(NotificationChannel channel, int batchSize, CancellationToken cancellationToken);
}

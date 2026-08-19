// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

// The digest worker's read (#2862): the digest-flagged notifications on a channel whose batch time has
// arrived. A dedicated interface (not a new method on INotificationRepository) so the many INotificationRepository
// fakes are untouched — only the digest worker depends on this.
public interface IDigestDeliveryQuery
{
    // maxRetryCount is not decoration (#4133): the digest worker records a transient send failure as
    // WillRetry: true, and until this parameter existed nothing selected a Failed row, so that flag was a
    // promise nothing kept — the row sat marked "will retry" forever. It mirrors
    // INotificationRepository.GetDueForDeliveryAsync's ceiling exactly, because it answers the same
    // question for the same rows.
    Task<IReadOnlyList<NotificationRequest>> GetDueAsync(NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken cancellationToken);
}

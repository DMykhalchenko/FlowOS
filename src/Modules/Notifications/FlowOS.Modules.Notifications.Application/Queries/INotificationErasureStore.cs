// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Entities;

namespace FlowOS.Modules.Notifications.Application.Queries;

// Kept apart from INotificationRepository on purpose: this read is only for the personal-data erasure (#8685), and a second
// interface leaves every other implementer of the repository alone.
public interface INotificationErasureStore
{
    // Up to `take` rows addressed to this recipient ref, in every tenant and in none, that can be erased NOW: a row whose delivery is
    // still in flight is not returned (it needs its address), so every row returned is one the caller will change and the next call
    // no longer sees. Tracked.
    Task<IReadOnlyList<NotificationRequest>> GetErasableByRecipientAsync(string recipientRef, int take, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

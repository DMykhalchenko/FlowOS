// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;

namespace FlowOS.Modules.Notifications.Application.Queries;

// Kept apart from INotificationErasureStore for the reason that one gives for itself: a second narrow interface leaves every other implementer alone.
// For the host's merge of two clients (#7486) only.
public interface INotificationClientMergeStore
{
    // Up to `take` requests of this tenant addressed to this recipient ref whose delivery is still ahead (Requested, or Failed with a retry coming) —
    // the rows a dispatcher will still read the recipient of. Tracked.
    Task<IReadOnlyList<NotificationRequest>> GetUndeliveredByRecipientAsync(TenantId tenantId, string recipientRef, int take, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

// Kept apart from INotificationErasureStore for the reason that one gives for itself: a second narrow interface leaves every other implementer alone.
// For the host's merge of two clients (#7486) only.
public interface INotificationClientMergeStore
{
    // Up to `take` requests of this tenant addressed to this recipient ref whose delivery is still ahead (Requested, or Failed with a retry coming) —
    // the rows a dispatcher will still read the recipient of. Tracked.
    Task<IReadOnlyList<NotificationRequest>> GetUndeliveredByRecipientAsync(TenantId tenantId, string recipientRef, int take, CancellationToken cancellationToken);

    // Whether this recipient already holds a request still to be delivered under the same (correlation, channel, template). A row Failed with a retry coming counts:
    // a retry resets it to Requested, and two Requested rows under one key are what the filtered unique index refuses. Asked per row, so no cap can hide one.
    Task<bool> HoldsUndeliveredAsync(TenantId tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

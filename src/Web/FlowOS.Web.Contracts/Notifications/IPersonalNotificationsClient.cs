// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications;

// #2673 — THE TENANT IS GONE FROM THIS INTERFACE, and that is the fix.
//
// Every method used to take a `Guid tenantId`, and both callers had exactly one place to get one: the
// reader's `tenant_id` claim. A student has no such claim — they do not BELONG to a studio, they are a
// CLIENT of one, possibly of several. So NotificationsPage bailed to its ERROR state and MainLayout's bell
// never counted, for the only role that actually receives notifications.
//
// Asking the caller for a tenant was the bug. A person's notifications are theirs whichever studio sent
// them, so the identity is all that is needed — and this client resolves every ref that identity is
// addressed by, across every studio.
public interface IPersonalNotificationsClient
{
    Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetMyNotificationsAsync(
        Guid actorId, CancellationToken cancellationToken);

    Task<NotificationsAdminResult<int>> GetMyUnreadCountAsync(
        Guid actorId, CancellationToken cancellationToken);

    Task<NotificationsAdminResult<bool>> MarkMyNotificationsReadAsync(
        Guid actorId, CancellationToken cancellationToken);

    // #2864 — mark ONE notification read (recipient-scoped, like the mark-all above). Value is true when a
    // previously-unread notification the caller owns was marked; false when the id was not theirs or already
    // read — so the caller need not re-fetch to know it took.
    Task<NotificationsAdminResult<bool>> MarkOneReadAsync(
        Guid actorId, Guid notificationId, CancellationToken cancellationToken);

    // #8762 layer 11 — «Сховати»: take ONE notification off the caller's list (recipient-scoped; hiding also reads it). True when something of theirs was hidden.
    // A default member so a test double that knows nothing of hiding stays valid.
    Task<NotificationsAdminResult<bool>> HideOneAsync(Guid actorId, Guid notificationId, CancellationToken cancellationToken)
        => Task.FromResult(NotificationsAdminResult<bool>.Success(false));
}

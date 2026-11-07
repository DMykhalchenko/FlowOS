// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

public interface INotificationRepository
{
    Task<NotificationRequest?> FindAsync(NotificationId id, TenantId? tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken cancellationToken);

    // The «Сповіщення» cell's window (#2514): every notification REQUESTED in [from, to], any status,
    // newest first. GetPendingAsync above is unbounded by design (the delivery sweep wants everything
    // outstanding) — which was fine for a background worker and wrong for a UI read, where it was the one
    // genuinely unbounded list in the whole /admin/* inventory. The cell reads through this instead.
    Task<IReadOnlyList<NotificationRequest>> GetInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    // Background delivery sweep — deliberately tenant-unscoped; each returned row carries its own
    // TenantId, which callers must pass explicitly into every downstream call.
    Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken cancellationToken);
    Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken cancellationToken);
    // Background fallback sweep (#6233): the still-unread rows of ONE template on ONE channel requested
    // in [requestedFromUtc, requestedToUtc). Bounded on both sides on purpose — a fallback only ever
    // matters shortly after its delay, so the sweep must not rescan every unread row that ever existed.
    Task<IReadOnlyList<NotificationRequest>> GetUnreadAsync(
        TenantId tenantId, NotificationChannel channel, string templateKey,
        DateTimeOffset requestedFromUtc, DateTimeOffset requestedToUtc, CancellationToken cancellationToken);
    // Duplicate-request check: has this exact (recipient, correlation, channel, template) already
    // been requested? Scoped to all four so an unrelated notification reusing the same correlation
    // key (e.g. a different template for the same booking) isn't wrongly treated as a duplicate.
    Task<bool> ExistsForCorrelationAsync(TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken cancellationToken);
    // Requeue-safe duplicate check: has ANY row — regardless of status — already been requested for
    // this exact (recipient, correlation, channel, template)? ExistsForCorrelationAsync above is
    // pending-only for most channels, which is correct for an ordinary at-least-once retry (the first
    // attempt may still be Requested) but wrong for an operator requeue (#5987), which deliberately
    // replays a message whose subscriber already reached Sent — see
    // docs/architecture/domain-event-outbox.md → "Requeue safety" (#6019/#6053). Callers use this
    // instead of ExistsForCorrelationAsync only when OutboxMessage.WasRequeued is true.
    Task<bool> ExistsAnyStatusForCorrelationAsync(TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken cancellationToken);
    Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken cancellationToken);
    // Personal "my notifications" surface (#1964) — a recipient can be addressed by more than one
    // RecipientRef scheme (e.g. "actor:<guid>" and a linked "client:<guid>"), so callers pass every
    // ref that identifies them, newest first.
    //
    // DELIBERATELY TENANT-UNSCOPED (#2673), like GetDueForDeliveryAsync above, and for the same reason:
    // the tenant is a property of the NOTIFICATION, not of the person reading it. These reads used to take
    // a TenantId, and every caller had exactly one place to get it — the reader's `tenant_id` claim. A
    // STUDENT HAS NO SUCH CLAIM: they do not belong to a studio, they are a CLIENT of one (possibly of
    // several). So the page bailed before it read anything, and «мої сповіщення» was a permanent error page
    // for the only role that receives notifications at all.
    //
    // A teacher fares no better. `collaboration.invited` is addressed `actor:<invitee>` under the INVITING
    // studio's tenant — and an invitee is, by definition, not yet a member of it. The reader's tenant was
    // never the notification's tenant for anyone.
    //
    // The refs ARE the scope, and they are a tighter one than the tenant ever was: a `client:<guid>` is
    // already unique to one studio, an `actor:<guid>` is the person themselves, and the caller derives both
    // from the authenticated identity. Nothing another person could read is reachable through them — which
    // is the isolation that actually matters here.
    Task<IReadOnlyList<NotificationRequest>> GetByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, CancellationToken cancellationToken);
    Task<int> GetUnreadCountByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, CancellationToken cancellationToken);
    Task MarkReadByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken cancellationToken);
    // Marks ONE notification read — but only if it belongs to the recipient (its RecipientRef is in the
    // set the caller derived from the authenticated identity), the same isolation as the mark-all above:
    // a person cannot dismiss a notification that was never theirs. #6279: it also marks the row's unread
    // channel copies (same tenant, template and CorrelationKey), because one event is one notification.
    // Returns the rows touched, so the caller knows whether anything of the recipient's was still unread.
    Task<int> MarkReadByIdForRecipientRefsAsync(NotificationId id, IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken cancellationToken);
    // «Сховати» (#8762 layer 11): hides ONE notification from the recipient's list, the way MarkReadByIdForRecipientRefsAsync reads one — the id is filtered together with the
    // recipient refs, and the row's channel copies (same tenant, template and CorrelationKey) go with it, because one event is one notification. Hiding also reads. Returns the rows
    // touched. No default behaviour on purpose: a double asked to hide fails loudly instead of answering «nothing to hide».
    Task<int> HideByIdForRecipientRefsAsync(NotificationId id, IReadOnlyCollection<string> recipientRefs, DateTimeOffset hiddenAtUtc, CancellationToken cancellationToken)
        => throw new NotSupportedException("HideByIdForRecipientRefsAsync must be implemented.");
    // Persists a newly-created NotificationRequest, returning false (instead of throwing) if it
    // violates the DB's filtered unique index on pending (Requested) correlations — the real guard
    // against two concurrent RequestNotificationCommand calls both passing ExistsForCorrelationAsync
    // before either commits. Keeps EF/Postgres-specific exception handling inside Infrastructure.
    Task<bool> TryAddAsync(NotificationRequest notification, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

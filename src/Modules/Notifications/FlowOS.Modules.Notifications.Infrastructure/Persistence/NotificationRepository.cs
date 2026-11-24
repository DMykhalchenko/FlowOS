// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationRepository : INotificationRepository, INotificationReadStateRepository, INotificationFallbackStatusQuery
{
    private readonly NotificationsDbContext _db;

    public NotificationRepository(NotificationsDbContext db) => _db = db;

    public Task<NotificationRequest?> FindAsync(NotificationId id, TenantId? tenantId, CancellationToken cancellationToken)
        => _db.Notifications.FirstOrDefaultAsync(n => n.Id == id && n.TenantIdOrNull == tenantId, cancellationToken);

    public Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.Notifications
              .Where(n => n.TenantIdOrNull == tenantId && n.Status == NotificationDeliveryStatus.Requested)
              .ToListAsync(cancellationToken)
              .ContinueWith(t => (IReadOnlyList<NotificationRequest>)t.Result, TaskScheduler.Default);

    public async Task<IReadOnlyList<NotificationRequest>> GetInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.Notifications
            .Where(n => n.TenantIdOrNull == tenantId && n.RequestedAtUtc >= from && n.RequestedAtUtc <= to)
            .OrderByDescending(n => n.RequestedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(
        NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken cancellationToken)
    {
        // #2861 — a quiet-hours-deferred row (DeferUntilUtc in the future) is not yet due; it becomes
        // visible on the first sweep after its window ends (the workers poll every 30s, so no scheduler is
        // needed). "now" is read here rather than passed in so the interface — and its many fakes — stay
        // unchanged. Deferral never changes Status, so the pending-correlation unique index (status = 1) and
        // the retry logic are untouched.
        var nowUtc = DateTimeOffset.UtcNow;
        return _db.Notifications
              .Where(n => n.Channel == channel
                  && !n.IsDigest   // #2862 — digest-batched items are delivered by the digest worker, not one-by-one here
                  && (n.DeferUntilUtc == null || n.DeferUntilUtc <= nowUtc)
                  && (n.Status == NotificationDeliveryStatus.Requested
                      // #3862 — WillRetry is the dispatcher's own verdict at the moment of failure; a row it
                      // marked non-retryable must not be picked up again just because RetryCount is still
                      // under the ceiling, or the notification centre's "no further attempt" (#3672) is a lie.
                      || (n.Status == NotificationDeliveryStatus.Failed && n.WillRetry && n.RetryCount < maxRetryCount)))
              .OrderBy(n => n.RequestedAtUtc)
              .Take(batchSize)
              .ToListAsync(cancellationToken)
              .ContinueWith(t => (IReadOnlyList<NotificationRequest>)t.Result, TaskScheduler.Default);
    }

    public async Task<IReadOnlyList<NotificationRequest>> GetUnreadAsync(
        TenantId tenantId, NotificationChannel channel, string templateKey,
        DateTimeOffset requestedFromUtc, DateTimeOffset requestedToUtc, CancellationToken cancellationToken)
        => await _db.Notifications
            .Where(n => n.TenantIdOrNull == tenantId && n.Channel == channel && n.TemplateKey == templateKey
                && !n.IsRead && n.RequestedAtUtc >= requestedFromUtc && n.RequestedAtUtc < requestedToUtc)
            .OrderBy(n => n.RequestedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.Notifications.CountAsync(n => n.TenantIdOrNull == tenantId && !n.IsRead, cancellationToken);

    public Task<bool> ExistsForCorrelationAsync(
        TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken cancellationToken)
        // On a DISPATCHED channel only a still-pending (Requested) row counts as a duplicate — a terminal
        // Sent/Failed row must not permanently block a later, deliberate resend under the same correlation
        // key. This in-memory check is a fast-path only; the DB's filtered unique index is the real guard
        // against two concurrent requests both passing this check (#1966 code review).
        //
        // #3679 — in-app is the exception, and it must mirror `ux_notification_requests_inapp_correlation`
        // exactly or the two disagree: there, uniqueness ignores status, because an in-app row is the
        // notification rather than an attempt to deliver one and a display marks it Sent. A fast path that
        // still asked for Requested would report "not a duplicate" for a nudge already shown, and the
        // caller would then hit the index and surface a DuplicateRequest error instead of quietly skipping.
        //
        // #5719 — a registered one-shot reminder template is the SECOND exception, for a different reason:
        // its caller (a sweeper, not a person) has no reminder state of its own and relies on this check as
        // its only idempotency record, so a terminal Sent row must count as a duplicate here too, or the
        // sweeper resends on its very next tick.
        => channel == NotificationChannel.InApp || OneShotReminderTemplates.Contains(templateKey)
            ? _db.Notifications.AnyAsync(n =>
                n.TenantIdOrNull == tenantId
                && n.RecipientRef == recipientRef
                && n.CorrelationKey == correlationKey
                && n.Channel == channel
                && n.TemplateKey == templateKey,
                cancellationToken)
            : _db.Notifications.AnyAsync(n =>
                n.TenantIdOrNull == tenantId
                && n.RecipientRef == recipientRef
                && n.CorrelationKey == correlationKey
                && n.Channel == channel
                && n.TemplateKey == templateKey
                && n.Status == NotificationDeliveryStatus.Requested,
                cancellationToken);

    public async Task<NotificationDeliveryStatus?> GetStatusForCorrelationAsync(
        TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, CancellationToken cancellationToken)
    {
        // The newest row of the channel for the matter: a resend under the same key supersedes the one before it.
        var statuses = await _db.Notifications
            .Where(n => n.TenantIdOrNull == tenantId && n.RecipientRef == recipientRef && n.CorrelationKey == correlationKey && n.Channel == channel)
            .OrderByDescending(n => n.RequestedAtUtc)
            .Select(n => (NotificationDeliveryStatus?)n.Status)
            .Take(1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return statuses.Count == 0 ? null : statuses[0];
    }

    public Task<bool> ExistsAnyStatusForCorrelationAsync(
        TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken cancellationToken)
        => _db.Notifications.AnyAsync(n =>
            n.TenantIdOrNull == tenantId
            && n.RecipientRef == recipientRef
            && n.CorrelationKey == correlationKey
            && n.Channel == channel
            && n.TemplateKey == templateKey,
            cancellationToken);

    public Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken cancellationToken)
        => _db.Notifications
              .Where(n => n.TenantIdOrNull == tenantId && !n.IsRead)
              .ExecuteUpdateAsync(s => s
                  .SetProperty(n => n.IsRead, true)
                  .SetProperty(n => n.ReadAtUtc, readAtUtc),
                  cancellationToken);

    // D52-X30 (#11384): the bell (its list and its badge) never reads a message's row — the row exists because it is the push, not because it is an event for the bell.
    private static readonly string[] MessageKeys = [.. NotificationTaxonomy.MessageTemplateKeys];

    // #2673 — the recipient refs are the scope; see INotificationRepository for why the tenant is not.
    // There is no global query filter on this context (tenant isolation here is an explicit Where, always),
    // so dropping it genuinely widens the read — to exactly the notifications addressed to this person, in
    // whichever studio addressed them.
    public Task<IReadOnlyList<NotificationRequest>> GetByRecipientRefsAsync(
        IReadOnlyCollection<string> recipientRefs, CancellationToken cancellationToken)
        => _db.Notifications
              .Where(n => recipientRefs.Contains(n.RecipientRef) && n.HiddenAtUtc == null && !MessageKeys.Contains(n.TemplateKey))
              .OrderByDescending(n => n.RequestedAtUtc)
              .ToListAsync(cancellationToken)
              .ContinueWith(t => (IReadOnlyList<NotificationRequest>)t.Result, TaskScheduler.Default);

    // #6279 — counts EVENTS, not rows. A notification is written once per channel, so one event sent on
    // three channels is three rows; the event is (tenant, template, CorrelationKey), deliberately without
    // RecipientRef because one person is addressed by several refs (actor: + client:). A row with an empty
    // key has no subject to share with another and counts on its own.
    public async Task<int> GetUnreadCountByRecipientRefsAsync(
        IReadOnlyCollection<string> recipientRefs, CancellationToken cancellationToken)
    {
        var unread = _db.Notifications.Where(n => !n.IsRead && recipientRefs.Contains(n.RecipientRef) && !MessageKeys.Contains(n.TemplateKey));

        var keyedEvents = await unread
            .Where(n => n.CorrelationKey != "")
            .Select(n => new { n.TenantIdOrNull, n.TemplateKey, n.CorrelationKey })
            .Distinct()
            .CountAsync(cancellationToken)
            .ConfigureAwait(false);
        var keyless = await unread
            .CountAsync(n => n.CorrelationKey == "", cancellationToken)
            .ConfigureAwait(false);

        return keyedEvents + keyless;
    }

    public Task MarkReadByRecipientRefsAsync(
        IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken cancellationToken)
        => _db.Notifications
              .Where(n => !n.IsRead && recipientRefs.Contains(n.RecipientRef))
              .ExecuteUpdateAsync(s => s
                  .SetProperty(n => n.IsRead, true)
                  .SetProperty(n => n.ReadAtUtc, readAtUtc),
                  cancellationToken);

    // The id is filtered TOGETHER with the recipient-ref set, so an id that is not this person's touches
    // nothing (the isolation is the Where, exactly as in the mark-all above).
    //
    // #6279 — reading one card reads the EVENT: the row and every unread channel copy of it (same tenant,
    // template and CorrelationKey, still within the reader's refs). The row itself is resolved regardless
    // of IsRead, because the card's representative copy may already be read while a sibling is not. An
    // empty key has no siblings, so it marks the row alone.
    public async Task<int> MarkReadByIdForRecipientRefsAsync(
        NotificationId id, IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken cancellationToken)
    {
        var row = await _db.Notifications
            .Where(n => n.Id == id && recipientRefs.Contains(n.RecipientRef))
            .Select(n => new { n.TenantIdOrNull, n.TemplateKey, n.CorrelationKey })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (row is null)
            return 0;

        var copies = row.CorrelationKey == ""
            ? _db.Notifications.Where(n => n.Id == id)
            : _db.Notifications.Where(n =>
                n.TenantIdOrNull == row.TenantIdOrNull && n.TemplateKey == row.TemplateKey && n.CorrelationKey == row.CorrelationKey);

        return await copies
            .Where(n => !n.IsRead && recipientRefs.Contains(n.RecipientRef))
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.IsRead, true)
                .SetProperty(n => n.ReadAtUtc, readAtUtc),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> HideByIdForRecipientRefsAsync(
        NotificationId id, IReadOnlyCollection<string> recipientRefs, DateTimeOffset hiddenAtUtc, CancellationToken cancellationToken)
    {
        var row = await _db.Notifications
            .Where(n => n.Id == id && recipientRefs.Contains(n.RecipientRef))
            .Select(n => new { n.TenantIdOrNull, n.TemplateKey, n.CorrelationKey })
            .SingleOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (row is null)
            return 0;

        var copies = row.CorrelationKey == ""
            ? _db.Notifications.Where(n => n.Id == id)
            : _db.Notifications.Where(n =>
                n.TenantIdOrNull == row.TenantIdOrNull && n.TemplateKey == row.TemplateKey && n.CorrelationKey == row.CorrelationKey);

        return await copies
            .Where(n => n.HiddenAtUtc == null && recipientRefs.Contains(n.RecipientRef))
            .ExecuteUpdateAsync(s => s
                .SetProperty(n => n.HiddenAtUtc, hiddenAtUtc)
                .SetProperty(n => n.IsRead, true)
                .SetProperty(n => n.ReadAtUtc, n => n.ReadAtUtc ?? hiddenAtUtc),
                cancellationToken)
            .ConfigureAwait(false);
    }

    // #6257 — projected in SQL to the four columns the feed needs plus the parameter bag (jsonb, read whole
    // because a key inside it cannot be selected through the value converter); the route is lifted out here.
    public async Task<IReadOnlyList<UnreadNotificationRef>> GetUnreadByRecipientRefsAsync(
        IReadOnlyCollection<string> recipientRefs, IReadOnlyCollection<string> templateKeys, CancellationToken cancellationToken)
    {
        var rows = await _db.Notifications
            .Where(n => !n.IsRead && recipientRefs.Contains(n.RecipientRef) && templateKeys.Contains(n.TemplateKey))
            .Select(n => new { n.Id, n.TenantIdOrNull, n.TemplateKey, n.CorrelationKey, n.Parameters })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.Select(r => new UnreadNotificationRef(
            r.Id.Value, r.TenantIdOrNull?.Value, r.TemplateKey, r.CorrelationKey,
            r.Parameters?.GetValueOrDefault(NotificationParameterKeys.TargetRoute)))];
    }

    public Task<int> MarkReadByIdsForRecipientRefsAsync(
        IReadOnlyCollection<NotificationId> ids, IReadOnlyCollection<string> recipientRefs,
        DateTimeOffset readAtUtc, CancellationToken cancellationToken)
        => _db.Notifications
              .Where(n => ids.Contains(n.Id) && !n.IsRead && recipientRefs.Contains(n.RecipientRef))
              .ExecuteUpdateAsync(s => s
                  .SetProperty(n => n.IsRead, true)
                  .SetProperty(n => n.ReadAtUtc, readAtUtc),
                  cancellationToken);

    public async Task<bool> TryAddAsync(NotificationRequest notification, CancellationToken cancellationToken)
    {
        _db.Notifications.Add(notification);

        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // ux_notification_requests_pending_correlation tripped — a concurrent request for the same
            // (tenant, recipient, correlation, channel, template) committed first. Detach the failed
            // entry so the DbContext isn't left tracking a half-added entity.
            _db.Entry(notification).State = EntityState.Detached;
            return false;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

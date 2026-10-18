// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Web.Notifications;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Feed;

// #6257 — which feed cell an unread notification counts on, and which of them a row or a cell clears. Pure:
// the composition root's half of «a cell's counter and the bell share one source and one read-state»
// (docs/ui/components/FlowFeedGroupBar/spec.md → *A count is UNREAD*).
//
// A counted notification's cell is, by default, the cell its card deep-links to — NotificationTarget.Resolve, the
// same answer the bell page acts on — so the badge and the card agree about where a notification belongs.
public static class FeedNotificationCells
{
    // «Оренда приміщень» (a sub-view of «Студії» since #6296) is read across every venue that offered the
    // practitioner a hall (actor-scoped), and its notification is written under the OFFERING studio's
    // tenant, never the reader's. Every other counted cell lists one studio's rows, so a notification
    // from another tenant does not belong to it. The set names the PARENT cell id, since CellOf resolves
    // through ResolveAlias to the parent before this check runs.
    private static readonly HashSet<string> ActorScoped = [FeedGroupPolicy.StudioRelationsId];

    // Counted templates that are actor-scoped by TEMPLATE, on a cell that is otherwise tenant-scoped. «Інтерес» is
    // a sub-view of «Бронювання» (#6236), whose count is per studio — but a session-interest request is
    // platform-owned (DEC-011 (only its InstructorAssignment part is DEC-031's)) and its notification is filed under TenantId.Platform, never the reader's
    // studio, so the tenant check would drop it for everyone, including the practitioner with no studio it
    // exists for. The unread read is already keyed on the reader's own recipient refs, so an actor-scoped
    // count cannot reach anyone else's. Scoping the whole «Бронювання» cell instead (ActorScoped) would let
    // another studio's booking notification count here, which is exactly what that tenant check prevents.
    private static readonly HashSet<string> ActorScopedTemplates =
        [SessionInterestRequestedNotificationHandler.TemplateKey];

    // The booking trio is placed by its SUBJECT rather than by its card. Its card deep-links by who received
    // it (#4139): the tenant's Host to «Бронювання», the class's linked instructor to /practitioner/schedule.
    // But a host who teaches their own classes IS the linked instructor, so their card goes to the schedule
    // while the booking itself sits in their studio's «Бронювання» — and read by the card alone, a studio
    // would never see a booking count at all (measured on the local demo stand, #6257). The subject is a
    // booking of the notification's tenant, so it belongs to that tenant's «Бронювання»; the tenant check in
    // On() is what keeps a collaborator's copy from another studio out.
    private static readonly HashSet<string> BookingSubjects =
    [
        BookingHostNotifiedNotificationHandler.TemplateKey,
        BookingHostCancellationNotificationHandler.CancelledTemplateKey,
        BookingHostCancellationNotificationHandler.SeatReleasedTemplateKey,
    ];

    // The templates that can count on a cell at all: those whose CorrelationKey is the id of a row the reader
    // can open, so opening that row reads them («opening a row marks its notifications read», owner ruling).
    // A notification about something no row stands for — attendance.host_registered_participant is keyed
    // "{occurrence}:{participant}", which no feed row carries — could only ever be cleared by «Прочитати
    // все», so it counts under the bell alone. Named here rather than discovered per row because the read
    // is filtered by it in SQL: a person who never clears the bell must not drag every row of every kind
    // through each ring refresh.
    public static readonly IReadOnlySet<string> CountedTemplateKeys = new HashSet<string>(BookingSubjects)
    {
        PaymentHostNotificationHandler.TemplateKey,
        PaymentRefundOwedHostAlertHandler.TemplateKey,
        OverSettledOrderHostAlertHandler.TemplateKey,
        HostLeaseProposedNotificationHandler.TemplateKey,
        // #6641 — a student's request to this practitioner: «Інтерес», a sub-view of «Бронювання». Its card
        // opens `?group=bookings&view=interest` (#6639), so CellOf places it there with no special case, and its
        // CorrelationKey is the request id, so opening the row reads it.
        SessionInterestRequestedNotificationHandler.TemplateKey,
    };

    // #6268 — the resolved id is run through ResolveAlias before it is trusted: a route (stored or the
    // catch-all in NotificationTarget.Resolve) can still name a cell a later fold retired (e.g. «waitlist»,
    // now a sub-view of «Бронювання»), and an alias-blind id would count on a cell that no longer exists,
    // silently dropping the badge (the same class of bug #6267/#6269's own redirects already guard against
    // at the ?group= layer).
    public static string? CellOf(UnreadNotificationRef notification)
    {
        if (!CountedTemplateKeys.Contains(notification.TemplateKey))
            return null;
        if (BookingSubjects.Contains(notification.TemplateKey))
            return FeedGroupPolicy.BookingsId;

        var groupId = NotificationTarget.FeedGroupOf(NotificationTarget.Resolve(notification.TemplateKey, notification.TargetRoute));
        return groupId is null ? null : FeedGroupPolicy.ResolveAlias(groupId, null).GroupId;
    }

    // The unread notifications that count on one cell for a reader standing in `tenantId` (null = a facet
    // with no tenant, which can only see actor-scoped cells).
    public static IReadOnlyList<UnreadNotificationRef> On(
        string cellId, IEnumerable<UnreadNotificationRef> unread, Guid? tenantId) =>
        [.. unread.Where(n => CellOf(n) == cellId
                              && (ActorScoped.Contains(cellId)
                                  || ActorScopedTemplates.Contains(n.TemplateKey)
                                  || (tenantId is { } t && n.TenantId == t)))];

    // One item, one count: a notification is written once per channel, and one item can collect several
    // (booked, then cancelled). So a cell counts distinct subjects, not rows.
    public static IReadOnlyDictionary<string, int?> Counts(
        IReadOnlyCollection<string> cellIds, IReadOnlyList<UnreadNotificationRef> unread, Guid? tenantId)
    {
        var counts = new Dictionary<string, int?>();
        foreach (var cellId in cellIds)
        {
            var count = On(cellId, unread, tenantId)
                .Select(n => n.CorrelationKey)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();
            if (count > 0)
                counts[cellId] = count;
        }

        return counts;
    }

    // The notifications a row clears when it is opened, from whichever cell it is opened in (a booking reached
    // through «Актуальне» is the same booking): every unread one whose subject IS the row. Every counted
    // cell's row id is its subject's id (BookingId, PaymentId, the credit's OrderId, HostLeaseId), which is
    // what the dispatching handlers write as the CorrelationKey — and a Guid is one subject wherever it is.
    public static IReadOnlyList<UnreadNotificationRef> ForRow(Guid rowId, IEnumerable<UnreadNotificationRef> unread) =>
        [.. unread.Where(n => Guid.TryParse(n.CorrelationKey, out var key) && key == rowId)];
}

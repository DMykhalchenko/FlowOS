// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.Feed;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Notifications;

// #2864 — where a notification's subject lives, so the center's cards deep-link instead of sitting inert.
//
// Two answers, in order. The EXACT record comes from the dispatching handler, which stores it on the row
// (NotificationParameterKeys.TargetRoute) because it holds the slot at dispatch time — #6345: the event a
// booking, waitlist or reminder notification is about is `/me/event/{slotId}`. The template-key switch
// below is only the SURFACE-level fallback, for keys whose handler records nothing and for rows written
// before their handler did: the row's CorrelationKey is the source aggregate's id (a BookingId, a
// WaitlistEntry id), not a slot id, so nothing here can recover the event from the row alone. Null means
// there is no meaningful destination — the card still marks read, it just does not navigate.
//
// #2907 — a booking/waitlist notification lands on «Актуальне» in the feed, NOT the retired /me/bookings.
// After #2903 folded the .me-tabs lists, /me/bookings is only a redirect to /me/feed; pointing here
// directly skips the redirect hop and names the surface where the booking actually lives now.
public static class NotificationTarget
{
    /// <summary>
    /// The exact event page a notification about one class opens (#6345). Stored by the dispatching handler,
    /// which holds the slot; never derived from the row later, since the row's CorrelationKey is not a slot.
    /// </summary>
    public static string ForEvent(Guid slotId) => $"/me/event/{slotId}";

    /// <summary>
    /// Where a booking notification's recipient sees what it is about, decided from the branch that resolved
    /// them (#4139). Called at DISPATCH and stored on the notification; never re-derived later.
    /// </summary>
    /// <param name="bookingId">The booking the notification is about, when there is one — a walk-in marked
    /// present on the roster has none (#6126), and its host lands on the cell without a row open.</param>
    public static string ForBookingHost(BookingHostRecipientKind kind, Guid slotId, Guid? bookingId = null) => kind switch
    {
        // #6345 — the class itself, not the whole schedule. EventDetail loads the slot by id alone
        // (GetEventDetailQuery carries no tenant), so it serves a collaborating practitioner whose own
        // tenant is not the slot's — the property #4139 chose /practitioner/schedule for — and it opens the
        // teacher's own view (sign-ups, no «Записатися») on the instructor match alone, with no facet to
        // switch into (EventDetail.RecomputeIdentityDerived).
        BookingHostRecipientKind.LinkedInstructor => ForEvent(slotId),
        // The Host branch resolves the tenant's OWN Host account, so the notification's tenant is the
        // recipient's tenant — which is exactly the claim «Бронювання» is built from
        // (DefaultActiveFeedStore → _bookings.GetAsync(tenantId)), and the cell FeedGroupPolicy grants
        // them. Not /me/event: EventDetail's host view is gated on the ACTIVE Host facet (#2762), which a
        // bare page link does not switch to, while a ?group= link does (FeedPage.SwitchToFacetOwningAsync).
        // #6345 — `&item=` opens the booking itself (BookingDetail, whose class row reaches the event).
        BookingHostRecipientKind.TenantHost => bookingId is { } booking
            ? $"{FeedGroup(FeedGroupPolicy.BookingsId)}&item={booking}"
            : FeedGroup(FeedGroupPolicy.BookingsId),
        _ => throw new InvalidOperationException("notification.unknown_booking_host_recipient_kind"),
    };

    /// <param name="storedTarget">
    /// The destination the dispatching handler recorded on the notification
    /// (<c>NotificationParameterKeys.TargetRoute</c>), if it recorded one. It WINS over the template key:
    /// it was decided where the answer was known, and the key by definition cannot carry it — that is the
    /// whole of #4139. A row written before this shipped has none, and falls through to the switch below
    /// exactly as it did.
    /// </param>
    public static string? Resolve(string templateKey, string? storedTarget = null)
    {
        // Not trusted blindly even though the only writer today is our own dispatch: this value is handed
        // straight to NavigationManager, and a full URL there is an open redirect. An app-relative path
        // only — and not a protocol-relative "//host", which starts with '/' and is not one.
        if (storedTarget is { Length: > 1 }
            && storedTarget.StartsWith('/')
            && !storedTarget.StartsWith("//", StringComparison.Ordinal))
        {
            return storedTarget;
        }

        if (string.IsNullOrWhiteSpace(templateKey))
            return null;

        return templateKey switch
        {
            // #2876 — each first-run nudge deep-links to the surface that COMPLETES its step, so opening the
            // card takes the person straight to the action (and marks the nudge read). Routes verified real.
            NudgeTemplateKeys.StudentCompleteProfile => "/me/account",
            NudgeTemplateKeys.StudentFindClass => "/me/feed",
            // The email form lives in the security section (SecuritySettingsBody → /account/change-email).
            NudgeTemplateKeys.StudentAddEmail => "/me/settings?active=security",
            NudgeTemplateKeys.TeacherSetDisciplines => "/practitioner/settings/disciplines",
            NudgeTemplateKeys.TeacherCreateClass => "/practitioner/events/new",
            NudgeTemplateKeys.HostCreateClass => "/admin/schedule/new",
            NudgeTemplateKeys.HostInviteClients => "/admin/crm/new",

            "collaboration.invited" => "/practitioner/collaborations",

            // #4132 / #4135 — the five HOST-addressed keys, which must stay ahead of the catch-all below:
            // that one was written for the student case (#2907) and swept the booking ones up by string
            // match after they were added, landing a host on /me/feed — their own STUDENT surface, showing
            // nothing about the class whose booking just changed.
            //
            // #4139 — the three BOOKING keys are now answered ABOVE, from the destination the dispatching
            // handler stored on the notification, and reach this line only on a row written before that
            // shipped (no stored target, and nothing can recover one: the row does not record which
            // branch resolved its recipient). For those, null remains the honest answer, and the reasoning
            // is the original one, kept because it is what the fix is shaped around:
            //
            // #4132 answered the three BOOKING keys with null, because BookingHostRecipientResolver
            // (#3871) sends them to EITHER the slot's linked instructor OR the tenant's Host account, and
            // the two live on different surfaces. That still holds, and #4135 re-derived WHY — the reason
            // #4132 gave (/practitioner/schedule vs /admin/schedule) had already expired, since the
            // /admin/* fold (epic #2473) made /admin/schedule a redirect into a feed group that
            // FeedGroupPolicy grants to Teacher and Host alike. The surfaces differ by SCOPING MODEL, not
            // by path:
            //
            //   · the linked instructor's «Розклад» is ACTOR-scoped and crosses tenants —
            //     GetTeacherFeedHandler resolves GetByLinkedActorIdsAsync([actorId]) with no tenant filter
            //     and returns each slot's own TenantId. A collaborating practitioner has their OWN tenant;
            //     this is why /practitioner/schedule survived the fold as a real page.
            //   · the Host's «Бронювання» is TENANT-scoped from the viewer's own tenant_id claim
            //     (DefaultActiveFeedStore → _bookings.GetAsync(tenantId)).
            //
            // So there is no one group id that serves both: pointing a collaborator at «Бронювання» shows
            // them THEIR studio's bookings, not the one they were told about, and a recipient with no
            // tenant claim gets no cell at all and falls back to «Актуальне» — the student surface, which
            // is exactly the defect #4132 was filed for. Giving these a destination needed the resolver to
            // report which branch dispatch took — which is what #4139 did: the branch decides the route
            // (ForBookingHost above), the handler stores it, and this switch is no longer asked.
            //
            // Null is a documented outcome — the card still marks read, it just does not navigate — and a
            // dead end costs the reader less than a wrong destination. It matters more than usual: the
            // EmailLetter shell (#4123) hangs its CTA on this resolver, and a letter cannot be corrected
            // after it is sent.
            BookingHostNotifiedNotificationHandler.TemplateKey => null,
            BookingHostCancellationNotificationHandler.CancelledTemplateKey => null,
            BookingHostCancellationNotificationHandler.SeatReleasedTemplateKey => null,

            // The two PAYMENT keys do resolve, and the ambiguity above never applied to them: they have
            // only ONE recipient class. PaymentHostNotificationHandler and OverSettledOrderHostAlertHandler
            // both address ITenantHostResolver.ResolveHostActorAsync — the tenant's Host account, never an
            // instructor — so the recipient's tenant IS the notification's tenant, which is precisely what
            // the tenant-scoped «Оплати» cell needs and what the booking trio above cannot promise. They
            // were swept into a "needs a recipient-aware resolver" argument that was never true of them.
            //
            // A `/me/feed?group=` route is NOT a student surface: the group decides the audience, and
            // FeedPage.SwitchToFacetOwningAsync (#2479) activates the facet that owns the cell. The
            // catch-all's bare `/me/feed` still is one, which is why these stay above it.
            //
            // «Оплати» rather than «Замовлення» for the over-settled one, though its subject is an order:
            // the orders cell is Pro-gated (DefaultActiveFeedStore — `FeedRole.Orders when … isProSubject`)
            // and carries SHOP orders, so a non-Pro studio would receive a letter pointing at a cell its
            // ring does not build. An unresolved balance is a payment fact, and «Оплати» has no such gate.
            PaymentHostNotificationHandler.TemplateKey => FeedGroup(FeedGroupPolicy.PaymentsId),
            OverSettledOrderHostAlertHandler.TemplateKey => FeedGroup(FeedGroupPolicy.PaymentsId),
            // #6257 — the third host-addressed payment key had no case and fell through to null, so its card
            // went nowhere and it could count on no cell. Same single recipient class (ITenantHostResolver)
            // and the same subject (a payment the cell lists) as the two above.
            PaymentRefundOwedHostAlertHandler.TemplateKey => FeedGroup(FeedGroupPolicy.PaymentsId),

            _ when templateKey.Contains("booking", StringComparison.Ordinal) => "/me/feed",
            _ when templateKey.Contains("waitlist", StringComparison.Ordinal) => "/me/feed",
            _ when templateKey.Contains("schedule", StringComparison.Ordinal) => "/calendar",
            _ => null,
        };
    }

    /// <summary>
    /// The feed cell a resolved route opens, or null when the route is not a feed cell (#6257). The inverse
    /// of <see cref="FeedGroup"/>, so a notification's cell is exactly the cell its card deep-links to.
    /// </summary>
    public static string? FeedGroupOf(string? route)
    {
        const string prefix = "/me/feed?group=";
        if (route is null || !route.StartsWith(prefix, StringComparison.Ordinal))
            return null;

        var group = route[prefix.Length..];
        var end = group.IndexOf('&');
        group = end < 0 ? group : group[..end];
        return group.Length == 0 ? null : group;
    }

    // The one place the query shape is written. A feed group is addressed by id, never by the folded
    // /admin/* route that redirects to it (#2907's rule — skip the redirect hop and name the surface).
    private static string FeedGroup(string groupId) => $"/me/feed?group={groupId}";
}

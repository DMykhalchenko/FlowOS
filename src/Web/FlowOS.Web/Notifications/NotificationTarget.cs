using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Web.Notifications;

// #2864 — where a notification's subject lives, so the center's cards deep-link instead of sitting inert.
//
// Resolved from the template key at SURFACE level — the person's feed / collaborations / calendar — not to
// the exact record. The notification carries a CorrelationKey, but it is the SOURCE aggregate's id (a
// BookingId, a WaitlistEntry id, a Collaboration id — see the *NotificationHandler classes), not a slot id,
// so an exact `/me/event/{slotId}` deep-link needs a cross-module id resolution that is a follow-up (#2907
// notes this: the CorrelationKey is not yet a slot ref). Every route below is a real, existing page. Null
// means there is no meaningful destination — the card still marks read, it just does not navigate.
//
// #2907 — a booking/waitlist notification lands on «Актуальне» in the feed, NOT the retired /me/bookings.
// After #2903 folded the .me-tabs lists, /me/bookings is only a redirect to /me/feed; pointing here
// directly skips the redirect hop and names the surface where the booking actually lives now.
public static class NotificationTarget
{
    public static string? Resolve(string templateKey)
    {
        if (string.IsNullOrWhiteSpace(templateKey))
            return null;

        return templateKey switch
        {
            // #2876 — each first-run nudge deep-links to the surface that COMPLETES its step, so opening the
            // card takes the person straight to the action (and marks the nudge read). Routes verified real.
            NudgeTemplateKeys.StudentCompleteProfile => "/me/profile",
            NudgeTemplateKeys.StudentFindClass => "/me/feed",
            NudgeTemplateKeys.TeacherSetDisciplines => "/practitioner/settings/disciplines",
            NudgeTemplateKeys.TeacherCreateClass => "/admin/schedule/new",
            NudgeTemplateKeys.HostCreateClass => "/admin/schedule/new",
            NudgeTemplateKeys.HostInviteClients => "/admin/crm/new",

            "collaboration.invited" => "/practitioner/collaborations",

            // #4132 — the three HOST-addressed booking keys resolve to null, and must stay ahead of the
            // catch-all below, which was written for the student case (#2907) and swept them up by string
            // match after they were added. A host opening one landed on /me/feed — their own STUDENT
            // surface, showing nothing about the class whose booking just changed.
            //
            // Null rather than a host route, because there is no single right one: BookingHostRecipientResolver
            // (#3871) sends these to EITHER the slot's linked instructor OR the tenant's Host account,
            // decided per slot, and those two people live on /practitioner/schedule and /admin/schedule
            // respectively. This method sees only a template key, so any static route it picked would be
            // wrong for whichever of the two actually received the mail. Null is a documented outcome here
            // — the card still marks read, it just does not navigate — and a dead end costs the reader
            // less than a wrong destination, which costs them a click to discover. It matters more than
            // usual now: the EmailLetter shell (#4123) hangs its CTA on this resolver, and a letter cannot
            // be corrected after it is sent.
            BookingHostNotifiedNotificationHandler.TemplateKey => null,
            BookingHostCancellationNotificationHandler.CancelledTemplateKey => null,
            BookingHostCancellationNotificationHandler.SeatReleasedTemplateKey => null,

            _ when templateKey.Contains("booking", StringComparison.Ordinal) => "/me/feed",
            _ when templateKey.Contains("waitlist", StringComparison.Ordinal) => "/me/feed",
            _ when templateKey.Contains("schedule", StringComparison.Ordinal) => "/calendar",
            _ => null,
        };
    }
}

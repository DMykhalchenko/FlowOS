namespace FlowOS.Web.Notifications;

// #2864 — where a notification's subject lives, so the center's cards deep-link instead of sitting inert.
//
// Resolved from the template key at SURFACE level — the person's bookings / collaborations / calendar —
// not to the exact record. The notification carries a CorrelationKey, but it is the SOURCE aggregate's id
// (a BookingId, a WaitlistEntry id, a Collaboration id — see the *NotificationHandler classes), not a
// slot id, so an exact `/me/event/{slotId}` deep-link needs a cross-module id resolution that is a
// follow-up. Every route below is a real, existing page (verified: /me/bookings, /practitioner/collaborations,
// /calendar). Null means there is no meaningful destination — the card still marks read, it just does not
// navigate (a digest-style list, or an unmapped type).
public static class NotificationTarget
{
    public static string? Resolve(string templateKey)
    {
        if (string.IsNullOrWhiteSpace(templateKey))
            return null;

        return templateKey switch
        {
            "collaboration.invited" => "/practitioner/collaborations",
            _ when templateKey.Contains("booking", StringComparison.Ordinal) => "/me/bookings",
            _ when templateKey.Contains("waitlist", StringComparison.Ordinal) => "/me/bookings",
            _ when templateKey.Contains("schedule", StringComparison.Ordinal) => "/calendar",
            _ => null,
        };
    }
}

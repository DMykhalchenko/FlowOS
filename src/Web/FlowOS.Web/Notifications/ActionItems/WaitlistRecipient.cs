// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// DEC-282 (#8781) — whom a waitlist event is about. The events keep `ClientId` as the wire name of the waiting person's id; for a PlatformActor
// entry it holds the ACTOR's id, and `SubjectKind` says so. A seat offered to an actor is addressed to the actor, never to a client that does not exist.
internal static class WaitlistRecipient
{
    public static RecipientRef Of(BookingSubjectKind kind, Guid id) =>
        kind == BookingSubjectKind.PlatformActor ? RecipientRef.ForActor(id) : RecipientRef.ForClient(id);
}

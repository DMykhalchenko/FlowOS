// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Domain.ValueObjects;

// DEC-281 / D28-B4 — the door the consent was given at. Persisted by number, so append-only and written out: a new door goes at the end.
public enum ConsentChannel
{
    // The public page of a space, `/s/{slug}` and the booking page of an event (the guest form).
    PublicPage = 1,

    // The embeddable booking widget (DEC-298).
    Widget = 2,

    // The sign-in door (DEC-290, D32-K-A6): the versions are recorded when the person signs in and books in one act.
    SignIn = 3,
}

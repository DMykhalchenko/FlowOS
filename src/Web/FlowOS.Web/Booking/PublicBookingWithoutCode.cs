// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Booking;

/// <summary>
/// DEC-282 item 5 (D28-C3, D28-K9) — «Записатися без облікового запису» is a booking with NO code: the visitor's typed phone is never proved,
/// so the Client is created flagged <c>IsPhoneUnconfirmed</c> and the space sees «телефон не підтверджено». Where the path is offered is one
/// rule here, asked by the page both to render the link and to refuse a call that did not come from it.
/// </summary>
internal static class PublicBookingWithoutCode
{
    /// <summary>The refusal key of a path that is not offered; the page falls back to its generic message for it.</summary>
    public const string UnavailableKey = "booking.guest_without_code_unavailable";

    /// <summary>
    /// Offered unless: a practitioner owns the class (DEC-276/DEC-281 — an account is required there, and a code goes with the phone);
    /// or the space takes only a card (DEC-396 — the card is paid after the code).
    /// </summary>
    public static bool IsOffered(bool ownedByPractitioner, bool paysByCard)
        => !ownedByPractitioner && !paysByCard;
}

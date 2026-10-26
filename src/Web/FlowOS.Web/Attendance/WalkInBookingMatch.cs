// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Attendance;

/// <summary>A confirmed booking on one class — the two ids the match below needs, nothing else. <c>PersonId</c> is the id the booking
/// is keyed by: the CRM client of a studio booking, or the platform actor of a practitioner's class in a rented hall (#7480).</summary>
public readonly record struct ConfirmedSlotBooking(Guid BookingId, Guid PersonId);

/// <summary>
/// #7328 / DEC-211 — «a payment is always bound to a booking». A walk-in the conductor admitted is a presence part AND a confirmed
/// booking of the same person; money for that person goes to the booking's order, and the roster shows them once. This is the one
/// place that decides "which booking is this person's". The key is the CRM client — the same id a surrogate part carries as its
/// subject, and the one a platform actor resolves to — so it never matches on a display name or a position in a list.
/// A walk-in with NO booking (the phone door, #6362) matches nothing here and keeps paying by its part.
/// </summary>
public static class WalkInBookingMatch
{
    public static Guid? BookingIdFor(IEnumerable<ConfirmedSlotBooking> confirmedBookings, Guid? personId)
    {
        if (personId is not { } person)
            return null;

        foreach (var booking in confirmedBookings)
        {
            if (booking.PersonId == person)
                return booking.BookingId;
        }

        return null;
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Booking;
using FlowOS.Web.Relationships;

namespace FlowOS.Web.Scheduling;

/// <summary>#13836 — what the person can do about a class they have not booked. The rules are the web sheet's own (EventDetail's dock).</summary>
public enum OpenClassAction
{
    /// <summary>Nothing: the class is cancelled, has begun, is not open for booking yet, is a taken individual one, or is led by this person.</summary>
    None = 0,

    /// <summary>One press books it (POST /api/me/bookings).</summary>
    Book = 1,

    /// <summary>The booking asks for a choice only the web page has: for whom.</summary>
    BookOnWeb = 2,

    /// <summary>Full; one press joins the queue (POST /api/me/classes/{slotId}/queue).</summary>
    Queue = 3,

    /// <summary>The person already waits for a place.</summary>
    Waiting = 4,

    /// <summary>A seat is held for the person, who takes it by booking or declines it.</summary>
    TakeSeat = 5,
}

/// <summary>How a booking taken now will be settled.</summary>
public enum OpenClassPayment
{
    None = 0,
    Membership = 1,
    FirstFree = 2,
    Online = 3,
    OnlineOrAtThePlace = 4,
    AtThePlace = 5,
}

/// <summary>#14073 — the person's own place in the queue, and what the sheet says of it (board EventQueue).</summary>
public sealed record OpenClassQueue(Guid EntryId, int Place, bool TelegramConnected = false, MembershipVisitsLeft? MembershipLeft = null);

/// <summary>#14073 — the seat held for the person until the moment named (board TakeSeat).</summary>
public sealed record OpenClassOffer(Guid EntryId, DateTimeOffset ExpiresAtUtc);

/// <summary>
/// #13836 — the facts of a class the person has not booked, as the sheet of the board Detail says them. Facts only; the words are the UI library's.
/// The seats are a number, never names, and the leader is named, never identified.
/// </summary>
public sealed record OpenClassDto(
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    OpenClassAction Action,
    bool IsCancelled = false,
    // Set only while the space's booking gate is closed and it has said when it opens.
    DateTimeOffset? OpensAtUtc = null,
    string SpaceName = "",
    string? HallName = null,
    string? Address = null,
    string? RoutableAddress = null,
    bool IsOnline = false,
    bool IsHybrid = false,
    IReadOnlyList<string>? Conditions = null,
    int? ShelterMinutes = null,
    string? Description = null,
    string? TeacherName = null,
    IReadOnlyList<string>? Disciplines = null,
    bool IsIndividual = false,
    int Capacity = 0,
    // The seats taken; of a hybrid class, the hall's.
    int Booked = 0,
    long? PriceKopecks = null,
    OpenClassPayment Payment = OpenClassPayment.None,
    // The space's first class at its own price.
    long? FirstPriceKopecks = null,
    CouponOffer? Coupon = null,
    // The person holds a membership that does not cover this class.
    bool MembershipNotCovering = false,
    // Until this moment a cancellation costs nothing; null when the space gives no such window.
    DateTimeOffset? FreeCancelUntilUtc = null,
    // Who will see the person's phone after the booking; both null when nobody will be told.
    string? PhoneSeenBySpace = null,
    string? PhoneSeenByTeacher = null,
    OpenClassQueue? Queue = null,
    OpenClassOffer? Offer = null,
    // Where the online half of a hybrid class meets («Zoom», «GoogleMeet», …); null for any other class and when no provider is chosen.
    string? MeetingProvider = null,
    // #14117 — the dates of the class's series that still have a place, this one among them while it has; null when there is no other.
    IReadOnlyList<SeriesDateRow>? SeriesDates = null);

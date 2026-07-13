using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;

namespace FlowOS.Web.CRM;

public sealed record ClientCardModel(
    Guid Id,
    string FirstName,
    string LastName,
    string Email,
    string? Phone,
    string Status,
    bool IsErased,
    // #2168 — the one fact the «Запросити як учня» key hangs on: a client with an account is already a
    // student here, and inviting them again is offering a door they are standing inside.
    bool IsLinked,
    string? PrivateNote,
    int TotalBookings,
    int ConfirmedBookings,
    DateTimeOffset? LastSeenAt,
    MembershipDto? ActiveMembership,
    IReadOnlyList<BookingDto> RecentActivity);

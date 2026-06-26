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
    string? PrivateNote,
    int TotalBookings,
    int ConfirmedBookings,
    DateTimeOffset? LastSeenAt,
    MembershipDto? ActiveMembership,
    IReadOnlyList<BookingDto> RecentActivity);

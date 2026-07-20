using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Modules.Booking.Application.Queries;

public sealed record BookingDto(
    Guid Id,
    Guid ClientId,
    Guid SlotId,
    string Status,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? ConfirmedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReasonCode,
    // #3104 — the membership this booking was admitted on, or null. #3108 persisted it and no read path
    // exposed it, so it was write-only: stored on every booking and visible to nothing. Attendance needs
    // to READ it, because deducting a visit must draw on the membership the person was actually let in
    // on — re-resolving "the usable membership" at attendance time is a second, independent choice that
    // can land on a different one (a membership added since, the original expired, and «soonest-expiring
    // first» then answering differently). A test asserting the balance fell by one passes either way.
    //
    // null has TWO unrelated causes and must not be collapsed: a booking made before #3108's migration
    // (the column did not exist) and a pay-per-class booking (no membership ever admitted it). Neither
    // may fall back to a fresh resolve — see MarkAttendanceCommand's call sites.
    Guid? MembershipId)
{
    public static BookingDto From(BookingAggregate b) => new(
        b.Id.Value,
        b.ClientId.Value,
        b.SlotId.Value,
        b.Status.ToString(),
        b.RequestedAtUtc,
        b.ConfirmedAtUtc,
        b.CancelledAtUtc,
        b.CancellationReasonCode,
        b.MembershipId);
}

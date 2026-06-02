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
    string? CancellationReasonCode)
{
    public static BookingDto From(BookingAggregate b) => new(
        b.Id.Value,
        b.ClientId.Value,
        b.SlotId.Value,
        b.Status.ToString(),
        b.RequestedAtUtc,
        b.ConfirmedAtUtc,
        b.CancelledAtUtc,
        b.CancellationReasonCode);
}

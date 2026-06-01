using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

public sealed record BookingConfirmed(
    TenantId TenantId,
    BookingId BookingId,
    DateTimeOffset OccurredAtUtc);

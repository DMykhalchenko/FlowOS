using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

public sealed record BookingCancelled(
    TenantId TenantId,
    BookingId BookingId,
    DateTimeOffset OccurredAtUtc,
    string ReasonCode);

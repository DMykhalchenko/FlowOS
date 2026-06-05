using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Events;

public sealed record WaitlistPromoted(
    TenantId TenantId,
    WaitlistEntryId EntryId,
    ClientId ClientId,
    SlotId SlotId,
    DateTimeOffset OccurredAtUtc);

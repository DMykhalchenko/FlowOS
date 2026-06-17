using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

public sealed record ActOccurrenceOpened(
    ActOccurrenceId OccurrenceId,
    SlotId SlotId,
    TenantId TenantId,
    DateTimeOffset OccurredAtUtc);

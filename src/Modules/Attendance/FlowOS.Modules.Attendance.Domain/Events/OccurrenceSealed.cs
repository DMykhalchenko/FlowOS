// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

public sealed record OccurrenceSealed(
    ActOccurrenceId OccurrenceId,
    SlotId SlotId,
    TenantId? TenantId,
    bool PresenceKeyAssembled,
    DateTimeOffset OccurredAtUtc);

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

public sealed record RecurringSlotsMaterialised(
    TenantId TenantId,
    RecurringScheduleId ScheduleId,
    int SlotCount,
    DateTimeOffset OccurredAtUtc);

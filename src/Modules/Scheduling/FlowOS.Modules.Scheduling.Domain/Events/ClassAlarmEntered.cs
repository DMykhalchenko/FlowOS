// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #7347 / DEC-229 item 5, DEC-266 — an alarm holds a class. FlowOS announces nothing of its own; the event is for the modules that
// must stop counting time against the class (Attendance). Nullable tenant like every class event (#4952).
public sealed record ClassAlarmEntered(
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    DateTimeOffset EnteredAtUtc);

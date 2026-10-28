// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #7347 — the alarm is over and the class is open again. It carries when the alarm began, so a reader can tell how long the class
// was held without looking the slot up.
public sealed record ClassAlarmEnded(
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    DateTimeOffset EndedAtUtc,
    DateTimeOffset EnteredAtUtc);

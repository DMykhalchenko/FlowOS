// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Domain.ValueObjects;

// Opaque reference to Scheduling.ScheduleSlot — no cross-module type dependency.
public readonly record struct SlotId(Guid Value)
{
    public static SlotId New() => new(Guid.NewGuid());
}

// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

public readonly record struct ScheduleSlotId(Guid Value)
{
    public static ScheduleSlotId New() => new(Guid.NewGuid());
}

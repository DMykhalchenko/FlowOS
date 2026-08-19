// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

public readonly record struct RecurringScheduleId(Guid Value)
{
    public static RecurringScheduleId New() => new(Guid.NewGuid());
}

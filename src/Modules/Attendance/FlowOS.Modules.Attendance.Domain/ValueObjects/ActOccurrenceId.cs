// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Domain.ValueObjects;

public readonly record struct ActOccurrenceId(Guid Value)
{
    public static ActOccurrenceId New() => new(Guid.NewGuid());
}

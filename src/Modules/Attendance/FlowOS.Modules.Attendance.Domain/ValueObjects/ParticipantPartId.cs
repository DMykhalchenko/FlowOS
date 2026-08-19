// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Domain.ValueObjects;

public readonly record struct ParticipantPartId(Guid Value)
{
    public static ParticipantPartId New() => new(Guid.NewGuid());
}

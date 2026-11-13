// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Gamification.Domain.ValueObjects;

public readonly record struct AttendedVisitId(Guid Value)
{
    public static AttendedVisitId New() => new(Guid.NewGuid());
}

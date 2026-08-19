// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

public readonly record struct StudioInstructorId(Guid Value)
{
    public static StudioInstructorId New() => new(Guid.NewGuid());
}

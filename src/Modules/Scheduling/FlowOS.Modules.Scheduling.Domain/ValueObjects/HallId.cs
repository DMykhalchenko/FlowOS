// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

public readonly record struct HallId(Guid Value)
{
    public static HallId New() => new(Guid.NewGuid());
}

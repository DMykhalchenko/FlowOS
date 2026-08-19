// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Platform;

public readonly record struct PlatformActorId(Guid Value)
{
    public static PlatformActorId New() => new(Guid.NewGuid());
    public static PlatformActorId From(Guid value) => new(value);

    public override string ToString() => Value.ToString();
}

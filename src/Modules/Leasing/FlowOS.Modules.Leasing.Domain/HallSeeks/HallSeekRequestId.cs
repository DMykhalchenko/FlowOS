// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.HallSeeks;

public readonly record struct HallSeekRequestId(Guid Value)
{
    public static HallSeekRequestId New() => new(Guid.NewGuid());
    public static HallSeekRequestId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

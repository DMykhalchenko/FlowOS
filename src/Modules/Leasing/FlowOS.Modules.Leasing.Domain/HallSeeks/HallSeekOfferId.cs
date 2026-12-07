// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.HallSeeks;

public readonly record struct HallSeekOfferId(Guid Value)
{
    public static HallSeekOfferId New() => new(Guid.NewGuid());
    public static HallSeekOfferId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

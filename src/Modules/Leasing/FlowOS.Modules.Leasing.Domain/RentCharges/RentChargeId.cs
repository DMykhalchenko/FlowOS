// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.RentCharges;

public readonly record struct RentChargeId(Guid Value)
{
    public static RentChargeId New() => new(Guid.NewGuid());
    public static RentChargeId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

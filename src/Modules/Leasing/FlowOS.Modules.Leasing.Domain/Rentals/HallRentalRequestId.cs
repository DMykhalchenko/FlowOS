// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.Rentals;

public readonly record struct HallRentalRequestId(Guid Value)
{
    public static HallRentalRequestId New() => new(Guid.NewGuid());
    public static HallRentalRequestId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

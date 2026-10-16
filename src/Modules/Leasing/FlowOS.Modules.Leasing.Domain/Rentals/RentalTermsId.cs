// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.Rentals;

public readonly record struct RentalTermsId(Guid Value)
{
    public static RentalTermsId New() => new(Guid.NewGuid());
    public static RentalTermsId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

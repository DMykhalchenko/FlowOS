// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

public readonly record struct DiscountCouponId(Guid Value)
{
    public static DiscountCouponId New() => new(Guid.NewGuid());
}

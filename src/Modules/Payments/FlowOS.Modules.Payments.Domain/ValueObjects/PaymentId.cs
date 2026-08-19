// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

public readonly record struct PaymentId(Guid Value)
{
    public static PaymentId New() => new(Guid.NewGuid());
}

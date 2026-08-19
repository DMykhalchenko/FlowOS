// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

public readonly record struct BillingPaymentMethodId(Guid Value)
{
    public static BillingPaymentMethodId New() => new(Guid.NewGuid());
}

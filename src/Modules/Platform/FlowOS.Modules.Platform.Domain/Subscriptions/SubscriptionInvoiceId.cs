// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

public readonly record struct SubscriptionInvoiceId(Guid Value)
{
    public static SubscriptionInvoiceId New() => new(Guid.NewGuid());
}

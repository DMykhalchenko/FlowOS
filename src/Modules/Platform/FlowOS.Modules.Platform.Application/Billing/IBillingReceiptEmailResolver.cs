// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// #4296 — resolves BillingChargeContext.ReceiptEmail for a subscription subject: the tenant's
// BillingContactEmail for a Studio, the account's own Email for a Practitioner. Absent in either case
// is a legitimate answer (null), not an error — the caller sends the charge with an empty
// rro_info.delivery_emails rather than blocking it.
public interface IBillingReceiptEmailResolver
{
    Task<string?> ResolveAsync(SubscriptionSubject subject, CancellationToken cancellationToken);
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// #4890 — resolves the legal instruments in force at the instant of a purchase, so the acceptance can be
// recorded by value on the Subscription.
//
// A PORT, not a query, because the documents are published by ContentHub and Platform does not reference
// it (nor should: the accepted snapshot must outlive that module's schema). The implementation lives in the
// composition root, which is the only layer that can see both, exactly like IBillingReceiptEmailResolver.
public interface IAcceptedTermsResolver
{
    // Returns one snapshot per REQUIRED kind. An empty or partial result means a required instrument is not
    // currently published — the caller refuses the purchase rather than selling under terms it cannot name.
    Task<IReadOnlyList<AcceptedLegalDocument>> ResolveInForceAsync(CancellationToken cancellationToken);
}

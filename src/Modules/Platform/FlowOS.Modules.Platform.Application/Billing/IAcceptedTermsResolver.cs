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
    // Returns one snapshot per kind currently published. A result missing a required kind means the seller
    // cannot name what it is selling under — StartSubscriptionPurchaseHandler refuses, rather than the
    // resolver deciding policy it does not own.
    Task<IReadOnlyList<AcceptedLegalDocument>> ResolveInForceAsync(CancellationToken cancellationToken);
}

// Which instruments a subscription purchase concludes. Here, in the Application layer, and NOT in the
// resolver that happens to fetch them: this is the seller's policy, so a second resolver implementation —
// or a bug in the one we have — cannot quietly sell under a shorter list. The handler enforces it.
public static class SubscriptionAcceptedTerms
{
    public static readonly IReadOnlyList<AcceptedLegalDocumentKind> Required =
    [
        AcceptedLegalDocumentKind.PublicOffer,
        AcceptedLegalDocumentKind.RefundPolicy,
    ];
}

// One instrument as a surface DISPLAYED it, carried back into the purchase so the handler can refuse a
// stale checkout. A Blazor Server circuit lives for hours and a deploy can publish a new edition inside
// one, so "the page read the same resolver" is not on its own enough to make the disclosure and the
// recorded evidence agree — only comparing them at purchase time is.
public sealed record AcceptedTermsEdition(AcceptedLegalDocumentKind Kind, int Version);

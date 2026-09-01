// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Web.Billing;

/// <summary>
/// #4890 — snapshots the legal instruments in force so a purchase can record what was accepted.
/// </summary>
/// <remarks>
/// Lives in the composition root because it is the ONLY layer that can see both sides: ContentHub
/// publishes the documents, Platform owns the subscription, and neither references the other. The
/// mapping between the two kind enums is by NAME, which
/// <c>AcceptedLegalDocumentKindParityGuardTests</c> holds to.
///
/// <para>Constructor-injects its repository rather than resolving a child scope per ADR-0014: this is
/// not a Web <c>I*Client</c> called from a component — it is resolved INSIDE the handler's own scope
/// (<c>SubscriptionBillingClient</c> already opens one per operation), so there is no circuit-scoped
/// context to race on.</para>
/// </remarks>
public sealed class AcceptedTermsResolver : IAcceptedTermsResolver
{
    // Every instrument a subscription purchase concludes. Both are acquirer-required (#4160) and both are
    // part of what the checkout line tells the buyer they are accepting, so a missing one is a refusal,
    // not a shorter list — see StartSubscriptionPurchaseHandler.
    private static readonly (AcceptedLegalDocumentKind Accepted, LegalDocumentKind Published)[] Required =
    [
        (AcceptedLegalDocumentKind.PublicOffer, LegalDocumentKind.PublicOffer),
        (AcceptedLegalDocumentKind.RefundPolicy, LegalDocumentKind.RefundPolicy),
    ];

    private readonly ILegalDocumentRepository _documents;

    public AcceptedTermsResolver(ILegalDocumentRepository documents) => _documents = documents;

    public async Task<IReadOnlyList<AcceptedLegalDocument>> ResolveInForceAsync(CancellationToken cancellationToken)
    {
        var accepted = new List<AcceptedLegalDocument>(Required.Length);

        foreach (var (acceptedKind, publishedKind) in Required)
        {
            var document = await _documents.FindPublishedAsync(publishedKind, cancellationToken).ConfigureAwait(false);
            // A published document always has an EffectiveFrom (Publish sets it and refuses without one),
            // but the property is nullable for the draft state, so an unpublished row cannot slip through
            // as a default timestamp — it is dropped, and the caller's completeness check refuses.
            if (document?.EffectiveFrom is not { } effectiveFrom)
                return [];

            accepted.Add(AcceptedLegalDocument.Create(
                acceptedKind, document.Id.Value, document.Version.Value, effectiveFrom));
        }

        return accepted;
    }
}

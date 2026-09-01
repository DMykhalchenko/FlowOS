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
    private readonly ILegalDocumentRepository _documents;

    public AcceptedTermsResolver(ILegalDocumentRepository documents) => _documents = documents;

    public async Task<IReadOnlyList<AcceptedLegalDocument>> ResolveInForceAsync(CancellationToken cancellationToken)
    {
        var accepted = new List<AcceptedLegalDocument>(SubscriptionAcceptedTerms.Required.Count);

        // The required set is the HANDLER's (SubscriptionAcceptedTerms.Required) — this resolver fetches
        // what it is asked for and reports what it found, so it cannot shorten the list a sale needs.
        // A kind that is not currently published is simply absent; the handler refuses on the gap.
        foreach (var kind in SubscriptionAcceptedTerms.Required)
        {
            var edition = await _documents
                .FindPublishedEditionAsync(ToPublishedKind(kind), cancellationToken)
                .ConfigureAwait(false);
            if (edition is null)
                continue;

            accepted.Add(AcceptedLegalDocument.Create(
                kind, edition.DocumentId, edition.Version, edition.EffectiveFrom));
        }

        return accepted;
    }

    // Name-for-name, held by AcceptedLegalDocumentKindParityGuardTests. Throws rather than degrading on an
    // unmapped kind: this runs at composition, where an unmapped required kind is a wiring defect, and
    // silently dropping it would sell under a shorter list than the handler was told to require.
    private static LegalDocumentKind ToPublishedKind(AcceptedLegalDocumentKind kind) => kind switch
    {
        AcceptedLegalDocumentKind.PublicOffer => LegalDocumentKind.PublicOffer,
        AcceptedLegalDocumentKind.RefundPolicy => LegalDocumentKind.RefundPolicy,
        _ => throw new InvalidOperationException($"No published legal document kind maps to {kind}."),
    };
}

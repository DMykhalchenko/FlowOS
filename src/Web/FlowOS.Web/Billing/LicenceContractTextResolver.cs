// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Web.Localization;

namespace FlowOS.Web.Billing;

/// <summary>
/// #6035 — resolves the published licence-contract text for <see cref="ISigningDocumentRenderer"/>'s
/// caller to pass in.
/// </summary>
/// <remarks>
/// Lives in the composition root for the same reason <see cref="AcceptedTermsResolver"/> does: ContentHub
/// publishes the document, Platform owns the signing request, and neither references the other.
/// Constructor-injects the query handler rather than resolving a child scope, mirroring
/// <see cref="AcceptedTermsResolver"/> (ADR-0014) — this resolver has no circuit-scoped context of its
/// own to race on; whatever calls it already controls the scope it runs in.
/// </remarks>
public sealed class LicenceContractTextResolver : ILicenceContractTextResolver
{
    private readonly GetPublishedLegalDocumentQueryHandler _handler;

    public LicenceContractTextResolver(GetPublishedLegalDocumentQueryHandler handler) => _handler = handler;

    public async Task<LicenceContractText?> ResolveCurrentAsync(string locale, CancellationToken cancellationToken = default)
    {
        var query = new GetPublishedLegalDocumentQuery(LegalDocumentKind.LicenceContract, locale, SupportedCultures.Default);
        var document = await _handler.HandleAsync(query, cancellationToken).ConfigureAwait(false);

        return document is null
            ? null
            : new LicenceContractText(document.Title, document.BodyMarkdown, document.Version, document.EffectiveFrom);
    }
}

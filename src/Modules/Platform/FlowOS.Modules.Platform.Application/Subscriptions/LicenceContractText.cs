// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Subscriptions;

/// <summary>
/// The published licence-contract text, already resolved to one locale. This is the explicit contract
/// #6035 crosses the ContentHub boundary with: Platform never references ContentHub (its own
/// <c>LegalDocument</c>/<c>LegalDocumentKind</c> stay invisible here), so whatever resolves this record —
/// <c>ILicenceContractTextResolver</c>, implemented in the Web composition root exactly like
/// <c>IAcceptedTermsResolver</c> — is the only place that sees both sides.
/// </summary>
public sealed record LicenceContractText(string Title, string BodyMarkdown, int Version, DateTimeOffset EffectiveFrom);

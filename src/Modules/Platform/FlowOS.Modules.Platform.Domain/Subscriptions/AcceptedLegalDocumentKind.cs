// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

/// <summary>Which legal instrument a buyer accepted when they bought a subscription (#4890).</summary>
/// <remarks>
/// Deliberately a Platform-local vocabulary rather than ContentHub's <c>LegalDocumentKind</c>: Platform
/// does not reference ContentHub, and it must not — the accepted document is carried BY VALUE, so the
/// evidence survives even if the publishing module changes. The two enums are kept name-for-name by
/// <c>AcceptedLegalDocumentKindParityGuardTests</c>, which is what makes the Web-layer resolver's
/// name-based mapping safe.
///
/// Persisted as a STRING, like ContentHub's own kind enum, so the append-only ordinal rule does NOT
/// apply: inserting and reordering values is free and RENAMING is the constrained operation — a rename
/// orphans every stored acceptance row, which is the one thing this record exists to prevent.
/// </remarks>
public enum AcceptedLegalDocumentKind
{
    /// <summary>The public offer — the contract itself; accepting it IS the purchase.</summary>
    PublicOffer,

    /// <summary>The refund/cancellation policy the offer incorporates.</summary>
    RefundPolicy,
}

// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.Aggregates;

/// <summary>
/// Which legal instrument a <see cref="LegalDocument"/> is. Determines its public route — except
/// <see cref="LicenceContract"/>, which has none (see its own remarks).
/// </summary>
/// <remarks>
/// Persisted as a STRING (<c>HasConversion&lt;string&gt;()</c>), like every other enum in this module.
/// So the append-only ordinal rule does NOT apply here: inserting and reordering values is free, and
/// RENAMING is the constrained operation instead — a rename silently orphans every stored row.
/// This is worth stating rather than leaving to inference, because the set will grow (CookiePolicy,
/// RefundPolicy, CommunityGuidelines) and the natural place for a new value is rarely the end.
/// </remarks>
public enum LegalDocumentKind
{
    PrivacyPolicy,
    TermsOfService,

    /// <summary>The acquirer-required public offer naming FlowOS as seller of the subscription (#4160).</summary>
    PublicOffer,

    /// <summary>The acquirer-required refund/cancellation policy for the subscription (#4160).</summary>
    RefundPolicy,

    /// <summary>
    /// The qualified-signature licence contract a subscriber signs (#4507/#6035) — a draft prepared FROM
    /// the public offer but a distinct, separately versioned instrument, rendered to PDF and signed per
    /// subscription rather than accepted by continuing to use the product. Has NO public route: it is
    /// read only through the signing flow (<c>ILicenceContractTextResolver</c>), never at an anonymous
    /// URL like the four kinds above — the admin authoring page's route sub-line names only those four.
    /// </summary>
    LicenceContract,
}

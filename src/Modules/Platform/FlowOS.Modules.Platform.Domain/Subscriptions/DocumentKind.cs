// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

/// <summary>What is being signed under a <see cref="DocumentSigningRequest"/> (#4507).</summary>
/// <remarks>
/// Persisted as a STRING, like <see cref="AcceptedLegalDocumentKind"/> — renaming a value would orphan
/// stored rows, but the set itself is not append-only-constrained.
/// </remarks>
public enum DocumentKind
{
    /// <summary>The one-time licence agreement, keyed by contract template version.</summary>
    LicenceContract,

    /// <summary>The recurring Акт приймання-передачі produced per confirmed subscription invoice.</summary>
    PeriodAct,
}

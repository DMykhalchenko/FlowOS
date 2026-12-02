// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.ContentHub.Domain.Aggregates;

/// <summary>The lifecycle of one version of a legal document.</summary>
/// <remarks>
/// Persisted as a STRING, so the append-only ordinal rule does not apply — see
/// <see cref="LegalDocumentKind"/> for the same note in full.
///
/// Deliberately NOT a reuse of <see cref="ContentPageStatus"/>. It needs <c>Superseded</c>, and it must
/// NOT have <c>Archived</c>: a published legal version is never withdrawn or deleted, because a consent
/// record taken against it must still resolve to readable text years later. Superseding replaces both
/// the <c>Unpublish</c> and <c>Archive</c> transitions the content-page siblings carry.
/// </remarks>
public enum LegalDocumentStatus
{
    Draft,
    Published,
    Superseded,

    /// <summary>Published with a date of effect still ahead (DEC-304 item 3): people can read it, it is not yet the instrument in force. Becomes <see cref="Published"/> at its date.</summary>
    Announced,
}

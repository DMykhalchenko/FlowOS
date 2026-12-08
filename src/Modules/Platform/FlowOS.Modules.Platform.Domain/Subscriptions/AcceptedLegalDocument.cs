// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Subscriptions;

/// <summary>
/// A by-value snapshot of ONE published legal instrument as it stood at the moment a buyer accepted it
/// (#4890). Owned by <see cref="Subscription"/>; immutable once written.
/// </summary>
/// <remarks>
/// <para><b>By value, not by reference.</b> <see cref="DocumentId"/> is the ContentHub
/// <c>LegalDocumentId</c> as a plain Guid, NOT a foreign key — Platform and ContentHub are separate
/// bounded contexts with separate mappings, and the two are never joined. It exists so the exact text
/// can still be resolved (<c>ILegalDocumentRepository.FindAsync</c>), but <see cref="Version"/> and
/// <see cref="EffectiveFrom"/> are copied so the acceptance stays legible on its own even if the
/// document is later superseded, re-keyed, or removed.</para>
///
/// <para>There is no locale here on purpose: a published version is ONE instrument that may be read in
/// several languages, and its translations are not separate legal texts.</para>
/// </remarks>
public sealed record AcceptedLegalDocument
{
    private AcceptedLegalDocument(
        AcceptedLegalDocumentKind kind, Guid documentId, int version, DateTimeOffset effectiveFrom)
    {
        Kind = kind;
        DocumentId = documentId;
        Version = version;
        EffectiveFrom = effectiveFrom;
    }

    private AcceptedLegalDocument() { }

    public AcceptedLegalDocumentKind Kind { get; private init; }

    /// <summary>The ContentHub document version's id, carried as an opaque Guid — never an FK.</summary>
    public Guid DocumentId { get; private init; }

    /// <summary>
    /// The published version the buyer saw. An int, not a display label, because the offer's own rule —
    /// "the edition in force at the time of payment governs" — is a COMPARISON against the current
    /// version, and a string cannot be ordered. Mirrors ContentHub's <c>DocumentVersion</c>.
    /// </summary>
    public int Version { get; private init; }

    /// <summary>The date that version took legal effect.</summary>
    public DateTimeOffset EffectiveFrom { get; private init; }

    /// <summary>
    /// The order_id of the purchase this acceptance concluded — the contract it belongs to (#5364).
    /// Empty until <see cref="Subscription.RecordTermsAcceptance"/> stamps it, because the accepting order
    /// is minted by the handler and is not knowable to <see cref="Create"/>.
    /// </summary>
    /// <remarks>
    /// This is what turns the owned collection from "the editions this subscription accepted" into "the
    /// editions accepted under EACH contract this subscription has had". A subject who lapses and
    /// resubscribes concludes a SECOND contract, potentially under a newer offer edition; without this
    /// column the second acceptance could only be stored by overwriting the first, which destroys the
    /// evidence of what the first buyer agreed to. #4890's own guard anticipated exactly this and refused
    /// a second acceptance so that a future resubscribe path would have to decide — this is that decision.
    /// </remarks>
    public string AcceptanceOrderId { get; private init; } = string.Empty;

    /// <summary>When this acceptance was recorded — per contract, not per subscription.</summary>
    public DateTimeOffset AcceptedAt { get; private init; }

    /// <summary>
    /// The person who started the purchase this acceptance concluded (DEC-429): the card that order saves is theirs. Null for an acceptance
    /// recorded before it was kept.
    /// </summary>
    public PlatformActorId? AcceptedBy { get; private init; }

    public static AcceptedLegalDocument Create(
        AcceptedLegalDocumentKind kind, Guid documentId, int version, DateTimeOffset effectiveFrom)
    {
        if (documentId == Guid.Empty)
            throw new InvalidOperationException("platform.subscription.accepted_document_id_required");
        if (version < 1)
            throw new InvalidOperationException("platform.subscription.accepted_document_version_invalid");

        return new AcceptedLegalDocument(kind, documentId, version, effectiveFrom);
    }

    // Stamped by the aggregate, never by the caller: the acceptance's contract is the aggregate's to assign.
    internal AcceptedLegalDocument UnderContract(string orderId, DateTimeOffset acceptedAt, PlatformActorId? acceptedBy)
        => this with { AcceptanceOrderId = orderId, AcceptedAt = acceptedAt, AcceptedBy = acceptedBy };
}

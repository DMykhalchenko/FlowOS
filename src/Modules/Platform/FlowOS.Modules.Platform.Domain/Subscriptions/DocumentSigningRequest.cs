// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// A qualified-signature workflow for one document — the one-time licence contract, or a recurring Акт
// per confirmed subscription invoice (#4507, DEC-125). A SIBLING aggregate to Subscription, not a field
// on it: signing is asynchronous and externally verified, and pulling it into Subscription would force
// every signing webhook through the same transactional lock that guards the charge state machine.
//
// Owner ruling 2026-09-05: the signature FOLLOWS payment, it never gates it — access opens on payment;
// this aggregate exists to produce the paper trail afterward, not to block anything upstream of itself.
//
// Marker-less and subject-keyed (SubscriptionSubject), like Subscription and BillingPaymentMethod — see
// DEC-125 and AGENTS.md's marker-less register.
public sealed class DocumentSigningRequest : IHasDomainEvents
{
    private readonly List<object> _events = [];

    public DocumentSigningRequestId Id { get; private set; }
    public SubscriptionId SubscriptionId { get; private set; }
    public SubscriptionSubject Subject { get; private set; }
    public DocumentKind Kind { get; private set; }
    public int DocumentVersion { get; private set; }

    // Set iff Kind == PeriodAct — the confirmed settlement this Act corresponds to. Null for a
    // LicenceContract, which has no per-invoice anchor.
    public SubscriptionInvoiceId? InvoiceId { get; private set; }

    public SigningIdentity Signer { get; private set; }
    public SigningStatus Status { get; private set; }
    public SignatureProvider? Provider { get; private set; }
    public SignatureProof? Proof { get; private set; }
    public string? FailureReason { get; private set; }

    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset? ExpiresAt { get; private set; }
    public DateTimeOffset? FinalizedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private DocumentSigningRequest() { }

    private DocumentSigningRequest(
        DocumentSigningRequestId id, SubscriptionId subscriptionId, SubscriptionSubject subject,
        DocumentKind kind, int documentVersion, SubscriptionInvoiceId? invoiceId, SigningIdentity signer,
        DateTimeOffset now)
    {
        Id = id;
        SubscriptionId = subscriptionId;
        Subject = subject;
        Kind = kind;
        DocumentVersion = documentVersion;
        InvoiceId = invoiceId;
        Signer = signer;
        Status = SigningStatus.Pending;
        RequestedAt = now;
    }

    public static DocumentSigningRequest Request(
        SubscriptionId subscriptionId, SubscriptionSubject subject, DocumentKind kind, int documentVersion,
        SigningIdentity signer, SubscriptionInvoiceId? invoiceId, DateTimeOffset now)
    {
        if (kind == DocumentKind.PeriodAct && invoiceId is null)
            throw new InvalidOperationException("platform.signing.act_requires_invoice");
        if (kind == DocumentKind.LicenceContract && invoiceId is not null)
            throw new InvalidOperationException("platform.signing.contract_forbids_invoice");
        if (documentVersion < 1)
            throw new InvalidOperationException("platform.signing.document_version_invalid");
        if (string.IsNullOrWhiteSpace(signer.FullName))
            throw new InvalidOperationException("platform.signing.signer_name_required");
        if (!Enum.IsDefined(signer.Role))
            throw new InvalidOperationException("platform.signing.signer_role_required");

        var request = new DocumentSigningRequest(
            DocumentSigningRequestId.New(), subscriptionId, subject, kind, documentVersion, invoiceId, signer, now);
        request._events.Add(new DocumentSigningRequested(
            request.Id, subscriptionId, subject, kind, documentVersion, invoiceId, now));
        return request;
    }

    public void BeginSigningSession(SignatureProvider provider, DateTimeOffset now)
    {
        if (Status != SigningStatus.Pending)
            throw new InvalidOperationException("platform.signing.invalid_transition");

        Status = SigningStatus.AwaitingSignature;
        Provider = provider;
        _events.Add(new SigningSessionStarted(Id, SubscriptionId, provider, now));
    }

    public void RecordSignatureVerified(SignatureProof proof, DateTimeOffset now)
    {
        if (Status != SigningStatus.AwaitingSignature)
            throw new InvalidOperationException("platform.signing.invalid_transition");
        if (proof.Provider != Provider)
            throw new InvalidOperationException("platform.signing.proof_provider_mismatch");

        Status = SigningStatus.Signed;
        Proof = proof;
        FinalizedAt = now;
        _events.Add(new DocumentSigned(Id, SubscriptionId, Subject, Kind, InvoiceId, proof.Provider, proof.CertificateSubject, now));
    }

    public void RecordVerificationFailed(string reason, DateTimeOffset now)
    {
        if (Status != SigningStatus.AwaitingSignature)
            throw new InvalidOperationException("platform.signing.invalid_transition");
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("platform.signing.failure_reason_required");

        Status = SigningStatus.VerificationFailed;
        FailureReason = reason;
        FinalizedAt = now;
        _events.Add(new SignatureVerificationFailed(Id, SubscriptionId, reason, now));
    }

    public void Expire(DateTimeOffset now)
    {
        if (Status is not (SigningStatus.Pending or SigningStatus.AwaitingSignature))
            throw new InvalidOperationException("platform.signing.invalid_transition");
        if (ExpiresAt is { } expiresAt && now < expiresAt)
            throw new InvalidOperationException("platform.signing.not_yet_expirable");

        Status = SigningStatus.Expired;
        FinalizedAt = now;
        _events.Add(new SigningRequestExpired(Id, SubscriptionId, now));
    }

    public void Cancel(string reason, DateTimeOffset now)
    {
        if (Status is SigningStatus.Signed or SigningStatus.Expired or SigningStatus.Cancelled)
            throw new InvalidOperationException("platform.signing.already_finalized");
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("platform.signing.failure_reason_required");

        Status = SigningStatus.Cancelled;
        FinalizedAt = now;
        _events.Add(new SigningRequestCancelled(Id, SubscriptionId, reason, now));
    }
}

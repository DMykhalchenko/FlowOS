// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Aggregates;

// #5887 — a Monobank callback whose payee's credential could not be resolved at delivery time
// (a disconnected provider, or the narrow #4601 race). ProcessMonobankCallbackHandler still answers
// 200 in that case (ADR-0009's IP-ban caveat: the endpoint is unauthenticated pre-signature, so a
// non-200 here is an unboundedly-replayable DoS vector, not just a redelivery signal to Monobank —
// see the handler's own comment). This aggregate is what replaces "swallowed and gone" with
// "held until the credential resolves again": ReconcileMonobankInvoicesHandler's replay sweep
// re-verifies the STORED signature against a freshly-resolved credential and, only if it still
// checks out, applies the same status/wallet-token transition the live callback would have.
//
// RawBodyCipherText holds the exact bytes verification needs to replay — never a redacted
// reconstruction — encrypted at rest via ICredentialEncryptionService because a wallet-creation
// callback's body carries the same card token SaveStoredPaymentMethodHandler treats as sensitive
// one call away. Encryption/decryption happens in the Application layer, same as everywhere else
// in this module — this aggregate only carries the ciphertext.
public sealed class QueuedMonobankCallback : ITenantOwned
{
    public QueuedMonobankCallbackId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public MonobankInvoiceId MonobankInvoiceId { get; private set; }
    // Traceability back to the settlement row this callback was meant to apply to — never used to
    // look the payment back up (MonobankInvoiceId already is unique for that, matching every sibling
    // lookup in this module), only carried for logs and debugging.
    public PaymentId PaymentId { get; private set; }
    // Monobank sends the payment-status callback and the walletData tokenization callback as two
    // SEPARATE deliveries for the same invoice (see ProcessMonobankCallbackCommand's own header
    // comment) — each can independently fail credential resolution, so this is part of the
    // uniqueness key rather than folded into one row that would lose whichever body arrived second.
    public bool IsWalletCallback { get; private set; }
    public string RawBodyCipherText { get; private set; } = string.Empty;
    public string XSignBase64 { get; private set; } = string.Empty;
    public DateTimeOffset ReceivedAt { get; private set; }
    public QueuedCallbackStatus Status { get; private set; }
    // Set on EVERY terminal transition (Replayed, Expired, VerificationFailed alike) — "when this
    // row stopped being Pending", not "when it was successfully replayed". Named for that broader
    // meaning so a reader does not infer success from its mere presence.
    public DateTimeOffset? ResolvedAt { get; private set; }

    // Required by EF Core for materialization.
    private QueuedMonobankCallback() { }

    private QueuedMonobankCallback(
        QueuedMonobankCallbackId id, TenantId tenantId, MonobankInvoiceId invoiceId, PaymentId paymentId,
        bool isWalletCallback, string rawBodyCipherText, string xSignBase64, DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        MonobankInvoiceId = invoiceId;
        PaymentId = paymentId;
        IsWalletCallback = isWalletCallback;
        RawBodyCipherText = rawBodyCipherText;
        XSignBase64 = xSignBase64;
        ReceivedAt = now;
        Status = QueuedCallbackStatus.Pending;
    }

    public static QueuedMonobankCallback Received(
        TenantId tenantId, MonobankInvoiceId invoiceId, PaymentId paymentId, bool isWalletCallback,
        string rawBodyCipherText, string xSignBase64, DateTimeOffset now) =>
        new(QueuedMonobankCallbackId.New(), tenantId, invoiceId, paymentId, isWalletCallback, rawBodyCipherText, xSignBase64, now);

    // #5887 review — deliberately NOT a "latest delivery wins" upsert. Two hazards that shape:
    // (1) this endpoint is unauthenticated pre-signature (the credential resolve that lands a
    // callback here happens BEFORE any verification), so an attacker who merely knows this
    // invoiceId could otherwise re-POST it forever, each hit resetting ReceivedAt and holding the
    // replay sweep's MaxAge expiry open indefinitely — exactly the "retried forever" outcome
    // INV-PAY-021 exists to rule out. (2) Monobank's delivery carries no ordering guarantee
    // (the same hazard #5060/#5886 name for the live path): a stale `failure` redelivery arriving
    // after an already-queued `success` must never silently discard it, and there is no signature
    // to arbitrate between the two candidates yet — the whole reason either is sitting here
    // unverified. First-captured-and-immutable sidesteps both: nothing about a row can change
    // between capture and replay, so there is nothing left to reset or clobber. A repository-level
    // upsert would therefore be a mistake here — see IQueuedMonobankCallbackRepository.TryAddAsync's
    // own comment: a redelivery while a row is already Pending is a pure no-op, never a write.

    public void MarkReplayed(DateTimeOffset now)
    {
        RequirePending();
        Status = QueuedCallbackStatus.Replayed;
        ResolvedAt = now;
        DiscardBody();
    }

    // The credential never resolved again inside the replay window, or the row it pointed at is
    // gone — either way there is nothing left to apply this callback to.
    public void MarkExpired(DateTimeOffset now)
    {
        RequirePending();
        Status = QueuedCallbackStatus.Expired;
        ResolvedAt = now;
        DiscardBody();
    }

    // The credential DID resolve, but the stored signature no longer verifies against it — a
    // tampered or corrupted payload, never applied on trust.
    public void MarkVerificationFailed(DateTimeOffset now)
    {
        RequirePending();
        Status = QueuedCallbackStatus.VerificationFailed;
        ResolvedAt = now;
        DiscardBody();
    }

    // #8695 / INV-PAY-021 — RequirePending makes every terminal row final, so nothing can replay it and
    // its body (which can carry the wallet card token) has no remaining purpose. Cleared in the same
    // transition, not by a later job: the ciphertext must not outlive the only thing it was kept for.
    // Empty strings rather than nullable columns, so no schema change.
    private void DiscardBody()
    {
        RawBodyCipherText = string.Empty;
        XSignBase64 = string.Empty;
    }

    private void RequirePending()
    {
        if (Status != QueuedCallbackStatus.Pending)
            throw new InvalidOperationException("payment.queued_callback_invalid_transition");
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Aggregates;

// #10937 B6 — the LiqPay twin of QueuedMonobankCallback (#5887). A LiqPay callback whose payee's credential could not be resolved at delivery time
// (a disconnected provider, or the narrow #4601 race) used to be answered 200 and forgotten: there was no replay queue and no sweep, so a real success
// was lost and the payment expired 24 h later with the money taken. Now the delivery is held until the credential resolves again;
// ReplayQueuedLiqPayCallbacksHandler hands the STORED data and signature back to the same handler a live delivery goes through, which re-verifies and
// applies it — verification is deferred, never weakened.
//
// Immutable once captured and plural per order reference, for the reasons the Monobank twin states: an unauthenticated caller who knows an order
// reference must not be able to reset a row's age or grow the table (one row per distinct body, at most MaxPerOrderRef), and LiqPay's delivery carries no
// ordering guarantee, so a queued `failure` must not shut out the `success` behind it.
//
// `Data` is the base64 JSON LiqPay signs; its card-token fields are as sensitive as Monobank's wallet body, so it is held encrypted (Application layer,
// ICredentialEncryptionService) and discarded on every terminal transition. Separate from the Monobank aggregate rather than a generalisation of it:
// the two rails key a payment differently (invoice id vs provider order reference) and carry different material to verify, and a shared table would
// need a discriminator on every query for nothing.
public sealed class QueuedLiqPayCallback : ITenantOwned
{
    public const int MaxPerOrderRef = 4;

    public QueuedLiqPayCallbackId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    // LiqPay's own reference for the payment (the callback's order_id) — what the live handler looks the payment up by.
    public string ProviderOrderRef { get; private set; } = string.Empty;
    // Traceability only, as on the Monobank twin; the payment is always looked up again by ProviderOrderRef.
    public PaymentId PaymentId { get; private set; }
    // SHA-256 hex of the PLAINTEXT data field: identifies a delivery without keeping it readable.
    public string BodyHash { get; private set; } = string.Empty;
    public string DataCipherText { get; private set; } = string.Empty;
    public string Signature { get; private set; } = string.Empty;
    public DateTimeOffset ReceivedAt { get; private set; }
    public QueuedCallbackStatus Status { get; private set; }
    // Set on EVERY terminal transition, not only a successful replay.
    public DateTimeOffset? ResolvedAt { get; private set; }

    // Required by EF Core for materialization.
    private QueuedLiqPayCallback() { }

    private QueuedLiqPayCallback(
        QueuedLiqPayCallbackId id, TenantId tenantId, string providerOrderRef, PaymentId paymentId,
        string bodyHash, string dataCipherText, string signature, DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        ProviderOrderRef = providerOrderRef;
        PaymentId = paymentId;
        BodyHash = bodyHash;
        DataCipherText = dataCipherText;
        Signature = signature;
        ReceivedAt = now;
        Status = QueuedCallbackStatus.Pending;
    }

    public static QueuedLiqPayCallback Received(
        TenantId tenantId, string providerOrderRef, PaymentId paymentId, string bodyHash, string dataCipherText, string signature, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerOrderRef);
        ArgumentException.ThrowIfNullOrWhiteSpace(bodyHash);
        return new(QueuedLiqPayCallbackId.New(), tenantId, providerOrderRef, paymentId, bodyHash, dataCipherText, signature, now);
    }

    public void MarkReplayed(DateTimeOffset now) => Resolve(QueuedCallbackStatus.Replayed, now);

    // The credential never resolved again inside the replay window, or the payment it pointed at is gone.
    public void MarkExpired(DateTimeOffset now) => Resolve(QueuedCallbackStatus.Expired, now);

    // The credential resolved but the stored signature does not verify against it — never applied on trust.
    public void MarkVerificationFailed(DateTimeOffset now) => Resolve(QueuedCallbackStatus.VerificationFailed, now);

    private void Resolve(QueuedCallbackStatus status, DateTimeOffset now)
    {
        if (Status != QueuedCallbackStatus.Pending)
            throw new InvalidOperationException("payment.queued_callback_invalid_transition");

        Status = status;
        ResolvedAt = now;
        // INV-PAY-021 / #8695: a terminal row is final, so the body (which can carry a card token) has no remaining purpose and must not outlive it.
        DataCipherText = string.Empty;
        Signature = string.Empty;
    }
}

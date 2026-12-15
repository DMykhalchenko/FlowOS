// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Payments.Domain.Aggregates;

// DEC-067 — sibling aggregate to Payment: a durable, reusable credential (opaque provider token +
// masked display), not a transaction. ProviderToken must never be exposed via query, DTO, log, or
// domain event (INV-PAY-006, mirrors INV-INT-003) — StoredPaymentMethodDto and the events below
// deliberately carry no ProviderToken field.
public sealed class StoredPaymentMethod : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public StoredPaymentMethodId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public PaymentClientId ClientId { get; private set; }
    public PaymentProvider Provider { get; private set; }
    public ProviderToken ProviderToken { get; private set; }
    // Deterministic lookup key for the token, since ProviderToken holds an at-rest-encrypted
    // ciphertext (non-deterministic per encryption) and can no longer be matched by equality —
    // the Application layer computes this (IProviderTokenHasher) before constructing this aggregate.
    public string TokenHash { get; private set; } = string.Empty;
    public MaskedCardDisplay Display { get; private set; }
    public StoredPaymentMethodStatus Status { get; private set; }
    public DateTimeOffset SavedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private StoredPaymentMethod() { }

    private StoredPaymentMethod(StoredPaymentMethodId id, TenantId tenantId, PaymentClientId clientId,
        PaymentProvider provider, ProviderToken token, string tokenHash, MaskedCardDisplay display, DateTimeOffset now)
    {
        Id = id; TenantId = tenantId; ClientId = clientId; Provider = provider;
        ProviderToken = token; TokenHash = tokenHash; Display = display;
        Status = StoredPaymentMethodStatus.Active; SavedAt = now;
    }

    public static StoredPaymentMethod Save(TenantId tenantId, PaymentClientId clientId, PaymentProvider provider,
        ProviderToken token, string tokenHash, MaskedCardDisplay display, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(token.Value))
            throw new InvalidOperationException("payment.stored_method_token_required");
        if (string.IsNullOrWhiteSpace(tokenHash))
            throw new InvalidOperationException("payment.stored_method_token_hash_required");
        if (!IsMaskedDisplay(display))
            throw new InvalidOperationException("payment_method.raw_card_data_forbidden");

        var method = new StoredPaymentMethod(StoredPaymentMethodId.New(), tenantId, clientId, provider, token, tokenHash, display, now);
        method._events.Add(new StoredPaymentMethodSaved(tenantId, method.Id, clientId, provider, now));
        return method;
    }

    // INV-PAY-005/027: a display is a mask, never card data. Last4 is what the provider gave: 2..4 characters
    // (LiqPay's callback yields a two-character suffix, Monobank's a four-character one), or EMPTY when the
    // provider gave no mask at all (#8701) — never a made-up digit string. Anything longer could be a PAN.
    private static bool IsMaskedDisplay(MaskedCardDisplay display) =>
        !string.IsNullOrWhiteSpace(display.Brand)
        && display.Last4 is { Length: 0 or (>= 2 and <= 4) }
        && display.ExpiryMonth is null or >= 1 and <= 12
        && display.ExpiryYear is null or >= 2000 and <= 2100;

    // Idempotent — a repeat Revoke on an already-Revoked method is a safe no-op (mirrors
    // PaymentProviderConnection.Disconnect's documented idempotency rule). Never a hard delete — the
    // row and its audit trail are preserved.
    public void Revoke(DateTimeOffset now)
    {
        if (Status == StoredPaymentMethodStatus.Revoked) return;

        Status = StoredPaymentMethodStatus.Revoked;
        RevokedAt = now;
        _events.Add(new StoredPaymentMethodRevoked(TenantId, Id, ClientId, Provider, now));
    }

    // #7486 / DEC-277 item 5 — the host merged two clients: the card on file follows its person onto the survivor. Idempotent (a redelivery finds
    // ClientId already moved). Only the owner changes — token, hash, mask and status are untouched; whether the survivor already holds the same
    // active card is the caller's question (the filtered unique index would refuse a second active row), answered by Revoke before the move.
    public void RepointClientOnMerge(PaymentClientId newClientId, DateTimeOffset now)
    {
        if (ClientId == newClientId)
            return;

        var previous = ClientId;
        ClientId = newClientId;
        _events.Add(new StoredPaymentMethodClientRepointedOnMerge(TenantId, Id, previous, newClientId, now));
    }

    // GDPR ERASURE (#2369, DEC-067). Revoking a method stops it being CHARGED; it does not stop the
    // ciphertext being HELD. Those are different promises, and only the second is what a person asks for
    // when they ask to be erased.
    //
    // This erases exactly the one thing money can be taken with — the provider token — and nothing else:
    // `TokenHash` (which identifies the card without being able to charge it), `Display` (the mask the
    // person recognises), the timestamps and the Saved/Revoked trail all survive. DEC-067 forbids a hard
    // delete precisely so the audit record can answer "did we hold this, and when did we stop?" — and it
    // still can. What it can no longer do is take money.
    //
    // Idempotent: erasing an already-erased method is a no-op, because erasure is a state of the world,
    // not an event you can run twice. The method is also REVOKED as a consequence: a payment method with
    // no token cannot be charged, and leaving it Active would be a lie the UI would faithfully repeat.
    public void EraseToken(DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(ProviderToken.Value))
            return;

        ProviderToken = new ProviderToken(string.Empty);
        _events.Add(new StoredPaymentMethodTokenErased(TenantId, Id, ClientId, Provider, now));

        Revoke(now);
    }

    // The token is gone — the row is now an audit record of a card we no longer hold.
    public bool IsTokenErased => string.IsNullOrEmpty(ProviderToken.Value);
}

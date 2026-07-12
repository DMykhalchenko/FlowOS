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

        var method = new StoredPaymentMethod(StoredPaymentMethodId.New(), tenantId, clientId, provider, token, tokenHash, display, now);
        method._events.Add(new StoredPaymentMethodSaved(tenantId, method.Id, clientId, provider, now));
        return method;
    }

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
}

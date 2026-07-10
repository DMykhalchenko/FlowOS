using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Aggregates;

// DEC-067 — sibling aggregate to Payment: a durable, reusable credential (opaque provider token +
// masked display), not a transaction. ProviderToken must never be exposed via query, DTO, log, or
// domain event (INV-PAY-006, mirrors INV-INT-003) — StoredPaymentMethodDto and the events below
// deliberately carry no ProviderToken field.
public sealed class StoredPaymentMethod : ITenantOwned
{
    private readonly List<object> _events = [];

    public StoredPaymentMethodId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public PaymentClientId ClientId { get; private set; }
    public PaymentProvider Provider { get; private set; }
    public ProviderToken ProviderToken { get; private set; }
    public MaskedCardDisplay Display { get; private set; }
    public StoredPaymentMethodStatus Status { get; private set; }
    public DateTimeOffset SavedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    // Required by EF Core for materialization.
    private StoredPaymentMethod() { }

    private StoredPaymentMethod(StoredPaymentMethodId id, TenantId tenantId, PaymentClientId clientId,
        PaymentProvider provider, ProviderToken token, MaskedCardDisplay display, DateTimeOffset now)
    {
        Id = id; TenantId = tenantId; ClientId = clientId; Provider = provider;
        ProviderToken = token; Display = display;
        Status = StoredPaymentMethodStatus.Active; SavedAt = now;
    }

    public static StoredPaymentMethod Save(TenantId tenantId, PaymentClientId clientId, PaymentProvider provider,
        ProviderToken token, MaskedCardDisplay display, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(token.Value))
            throw new InvalidOperationException("payment.stored_method_token_required");

        var method = new StoredPaymentMethod(StoredPaymentMethodId.New(), tenantId, clientId, provider, token, display, now);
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

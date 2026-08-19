// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Payments.Domain.Aggregates;

public sealed class PaymentProviderConnection : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public PaymentProviderConnectionId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public PaymentProvider Provider { get; private set; }
    public PaymentProviderConnectionStatus Status { get; private set; }
    public ProviderCredential CredentialRef { get; private set; }
    public int CredentialVersion { get; private set; }
    public PayoutDestination? PayoutDestination { get; private set; }
    public Guid ConnectedByUserId { get; private set; }
    public DateTimeOffset ConnectedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? DisconnectedAt { get; private set; }
    public DateTimeOffset? LastVerifiedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private PaymentProviderConnection() { }

    private PaymentProviderConnection(PaymentProviderConnectionId id, TenantId tenantId, PaymentProvider provider,
        ProviderCredential credential, PayoutDestination? payoutDestination, Guid connectedByUserId, DateTimeOffset now)
    {
        Id = id; TenantId = tenantId; Provider = provider;
        Status = PaymentProviderConnectionStatus.Connected;
        CredentialRef = credential;
        CredentialVersion = 1;
        PayoutDestination = payoutDestination;
        ConnectedByUserId = connectedByUserId;
        ConnectedAt = now;
        UpdatedAt = now;
    }

    public static PaymentProviderConnection Connect(TenantId tenantId, PaymentProvider provider,
        ProviderCredential credential, PayoutDestination? payoutDestination, Guid connectedByUserId, DateTimeOffset now)
    {
        RequireCredential(credential);
        if (payoutDestination is { } destination)
            RequirePayoutDestination(destination);

        var connection = new PaymentProviderConnection(
            PaymentProviderConnectionId.New(), tenantId, provider, credential, payoutDestination, connectedByUserId, now);
        connection._events.Add(new PaymentProviderConnected(tenantId, connection.Id, provider, connectedByUserId, now));
        return connection;
    }

    // Reuses this row after a prior Disconnect instead of accumulating history rows — one row per
    // (TenantId, Provider). Rejects reconnecting an already-Connected instance (INV-PAY-009's
    // in-aggregate half; the cross-row uniqueness for a brand-new first-time Connect is enforced by a
    // unique index at the persistence layer).
    public void Reconnect(ProviderCredential credential, PayoutDestination? payoutDestination, Guid connectedByUserId, DateTimeOffset now)
    {
        if (Status == PaymentProviderConnectionStatus.Connected)
            throw new InvalidOperationException("payment.provider_already_connected");

        RequireCredential(credential);
        if (payoutDestination is { } destination)
            RequirePayoutDestination(destination);

        Status = PaymentProviderConnectionStatus.Connected;
        CredentialRef = credential;
        CredentialVersion++;
        PayoutDestination = payoutDestination;
        ConnectedByUserId = connectedByUserId;
        ConnectedAt = now;
        UpdatedAt = now;
        DisconnectedAt = null;
        LastVerifiedAt = null;

        _events.Add(new PaymentProviderConnected(TenantId, Id, Provider, connectedByUserId, now));
    }

    public void RotateCredential(ProviderCredential newCredential, DateTimeOffset now)
    {
        RequireConnected();
        RequireCredential(newCredential);

        CredentialRef = newCredential;
        CredentialVersion++;
        UpdatedAt = now;
        LastVerifiedAt = null;

        _events.Add(new PaymentProviderCredentialRotated(TenantId, Id, Provider, CredentialVersion, now));
    }

    public void SetPayoutDestination(PayoutDestination payoutDestination, DateTimeOffset now)
    {
        RequireConnected();
        RequirePayoutDestination(payoutDestination);

        PayoutDestination = payoutDestination;
        UpdatedAt = now;

        _events.Add(new PayoutDestinationUpdated(TenantId, Id, Provider, now));
    }

    // Stamped only when the PROVIDER has demonstrably accepted this connection's credential — an inbound
    // callback whose signature validates against the tenant's own key, or a provider API call that
    // succeeded with the tenant's token. Locally signing an outbound request proves nothing and must not
    // call this: that was the shape of #3388, a field that read as "confirmed working" while nothing could
    // ever make it true. The stamp therefore belongs to the CREDENTIAL, not to the row — every transition
    // that replaces or drops the credential (Reconnect, RotateCredential, Disconnect) clears it.
    // Deliberately does NOT touch UpdatedAt: that field means "the configuration last changed", and this
    // fires on ordinary payment traffic. Bumping it would silently redefine it as "last payment callback".
    public void MarkVerified(DateTimeOffset now)
    {
        RequireConnected();

        LastVerifiedAt = now;

        _events.Add(new PaymentProviderVerified(TenantId, Id, Provider, now));
    }

    // Idempotent — a repeat Disconnect on an already-Disconnected row is a safe no-op, mirroring
    // ExternalAccount.Disconnect's precedent (INV-PAY-014).
    public void Disconnect(DateTimeOffset now, string? reasonCode = null)
    {
        if (Status == PaymentProviderConnectionStatus.Disconnected) return;

        Status = PaymentProviderConnectionStatus.Disconnected;
        CredentialRef = new ProviderCredential(string.Empty);
        DisconnectedAt = now;
        UpdatedAt = now;
        LastVerifiedAt = null;

        _events.Add(new PaymentProviderDisconnected(TenantId, Id, Provider, now, reasonCode));
    }

    private void RequireConnected()
    {
        if (Status != PaymentProviderConnectionStatus.Connected)
            throw new InvalidOperationException("payment.provider_not_connected");
    }

    private static void RequireCredential(ProviderCredential credential)
    {
        if (string.IsNullOrWhiteSpace(credential.CipherText))
            throw new InvalidOperationException("payment.credential_required");
    }

    private static void RequirePayoutDestination(PayoutDestination destination)
    {
        if (string.IsNullOrWhiteSpace(destination.MaskedAccountDisplay))
            throw new InvalidOperationException("payment.payout_destination_invalid");
    }
}

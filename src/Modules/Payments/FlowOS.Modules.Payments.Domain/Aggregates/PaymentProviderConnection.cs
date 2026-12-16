// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Payments.Domain.Aggregates;

// DEC-095 / ADR-0019 — deliberately NOT ITenantOwned. The subject of a connection may be a person
// rather than a studio, and a platform actor has no tenant (DEC-011 (only its InstructorAssignment part is DEC-031's)), so tenancy cannot be this
// aggregate's identity. See AGENTS.md → Development Rules for the three recorded exceptions and the
// test a fourth has to pass. Isolation is unchanged in mechanism: there was never a global query
// filter here — reads were always an explicit predicate, and that predicate now names the owner.
public sealed class PaymentProviderConnection : IHasDomainEvents
{
    private readonly List<object> _events = [];

    public PaymentProviderConnectionId Id { get; private set; }

    // DEC-094 rule 6 (#4545) — the party that connected this rail and that the money reaches.
    public ConnectionOwner Owner { get; private set; }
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
    // #10997 — when the provider first answered with its test status for this credential; null once it reports real money.
    public DateTimeOffset? TestModeSeenAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private PaymentProviderConnection() { }

    private PaymentProviderConnection(PaymentProviderConnectionId id, ConnectionOwner owner, PaymentProvider provider,
        ProviderCredential credential, PayoutDestination? payoutDestination, Guid connectedByUserId, DateTimeOffset now)
    {
        Id = id; Owner = owner; Provider = provider;
        Status = PaymentProviderConnectionStatus.Connected;
        CredentialRef = credential;
        CredentialVersion = 1;
        PayoutDestination = payoutDestination;
        ConnectedByUserId = connectedByUserId;
        ConnectedAt = now;
        UpdatedAt = now;
    }

    public static PaymentProviderConnection Connect(ConnectionOwner owner, PaymentProvider provider,
        ProviderCredential credential, PayoutDestination? payoutDestination, Guid connectedByUserId, DateTimeOffset now)
    {
        if (owner.IsUnowned)
            throw new InvalidOperationException("payment.connection_owner_required");

        RequireCredential(credential);
        if (payoutDestination is { } destination)
            RequirePayoutDestination(destination);

        var connection = new PaymentProviderConnection(
            PaymentProviderConnectionId.New(), owner, provider, credential, payoutDestination, connectedByUserId, now);
        connection._events.Add(new PaymentProviderConnected(owner, connection.Id, provider, connectedByUserId, now));
        return connection;
    }

    // Reuses this row after a prior Disconnect instead of accumulating history rows — one row per
    // (Owner, Provider). Rejects reconnecting an already-Connected instance (INV-PAY-009's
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
        TestModeSeenAt = null;

        _events.Add(new PaymentProviderConnected(Owner, Id, Provider, connectedByUserId, now));
    }

    public void RotateCredential(ProviderCredential newCredential, DateTimeOffset now)
    {
        RequireConnected();
        RequireCredential(newCredential);

        CredentialRef = newCredential;
        CredentialVersion++;
        UpdatedAt = now;
        LastVerifiedAt = null;
        TestModeSeenAt = null;

        _events.Add(new PaymentProviderCredentialRotated(Owner, Id, Provider, CredentialVersion, now));
    }

    public void SetPayoutDestination(PayoutDestination payoutDestination, DateTimeOffset now)
    {
        RequireConnected();
        RequirePayoutDestination(payoutDestination);

        PayoutDestination = payoutDestination;
        UpdatedAt = now;

        _events.Add(new PayoutDestinationUpdated(Owner, Id, Provider, now));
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

        _events.Add(new PaymentProviderVerified(Owner, Id, Provider, now));
    }

    // #10997 — a merchant switched to test mode in the provider's cabinet keeps its ordinary keys, so only the provider's own
    // answers tell. Like the stamp above it belongs to the credential and leaves UpdatedAt alone. Returns whether anything changed.
    public bool RecordProviderMode(bool testMode, DateTimeOffset now)
    {
        RequireConnected();

        if (testMode == TestModeSeenAt is not null)
            return false;

        TestModeSeenAt = testMode ? now : null;
        return true;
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
        TestModeSeenAt = null;

        _events.Add(new PaymentProviderDisconnected(Owner, Id, Provider, now, reasonCode));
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
        if (string.IsNullOrWhiteSpace(destination.MaskedAccountDisplay) || !ValueObjects.PayoutDestination.IsValidDisplay(destination.MaskedAccountDisplay))
            throw new InvalidOperationException("payment.payout_destination_invalid");
    }
}

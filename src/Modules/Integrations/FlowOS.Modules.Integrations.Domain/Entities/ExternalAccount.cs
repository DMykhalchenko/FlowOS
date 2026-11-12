// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;
using FlowOS.Modules.Integrations.Domain.Events;
using FlowOS.Modules.Integrations.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Integrations.Domain.Entities;

public sealed class ExternalAccount : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public ExternalAccountId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public ExternalProvider Provider { get; private set; }
    public ExternalCapability Capability { get; private set; }

    /// <summary>Provider-issued account identifier (e.g. Google sub, Meta user ID).</summary>
    public string ExternalAccountReference { get; private set; } = string.Empty;

    /// <summary>Encrypted token reference. Callers receive and store ciphertext; Infrastructure decrypts on use.</summary>
    public string AccessTokenRef { get; private set; } = string.Empty;

    /// <summary>Encrypted refresh token reference. Null when provider does not issue refresh tokens.</summary>
    public string? RefreshTokenRef { get; private set; }

    public DateTimeOffset? AccessTokenExpiresAt { get; private set; }
    public bool IsConnected { get; private set; }

    /// <summary>Incremented on every token rotation. Starts at 1.</summary>
    public int CredentialVersion { get; private set; }

    public Guid ConnectedByUserId { get; private set; }
    public DateTimeOffset ConnectedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }

    // G3b (#10278) — a connection made with the non-sensitive scope calendar.app.created: FlowOS writes only to
    // a secondary calendar «FlowOS» it creates on the account. False for one made earlier with calendar.events,
    // which keeps the primary calendar until the studio reconnects — nothing is migrated behind its back.
    public bool UsesAppCalendar { get; private set; }

    // The secondary calendar on the Google account; null until it has been created.
    public string? FlowOsCalendarId { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    private ExternalAccount() { } // for EF Core

    private ExternalAccount(
        ExternalAccountId id,
        TenantId tenantId,
        ExternalProvider provider,
        ExternalCapability capability,
        string externalAccountReference,
        string accessTokenRef,
        string? refreshTokenRef,
        DateTimeOffset? accessTokenExpiresAt,
        Guid connectedByUserId,
        DateTimeOffset now,
        bool usesAppCalendar)
    {
        Id = id;
        TenantId = tenantId;
        Provider = provider;
        Capability = capability;
        ExternalAccountReference = externalAccountReference;
        AccessTokenRef = accessTokenRef;
        RefreshTokenRef = refreshTokenRef;
        AccessTokenExpiresAt = accessTokenExpiresAt;
        IsConnected = true;
        UsesAppCalendar = usesAppCalendar;
        CredentialVersion = 1;
        ConnectedByUserId = connectedByUserId;
        ConnectedAt = now;
        UpdatedAt = now;

        _domainEvents.Add(new ExternalCredentialStored(id, tenantId, provider, capability, now));
    }

    public static ExternalAccount Connect(
        TenantId tenantId,
        ExternalProvider provider,
        ExternalCapability capability,
        string externalAccountReference,
        string accessTokenRef,
        string? refreshTokenRef,
        DateTimeOffset? accessTokenExpiresAt,
        Guid connectedByUserId,
        DateTimeOffset now,
        bool usesAppCalendar = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(externalAccountReference);
        ArgumentException.ThrowIfNullOrWhiteSpace(accessTokenRef);
        IntegrationErrors.ThrowIfProviderCapabilityMismatch(provider, capability);

        return new ExternalAccount(
            ExternalAccountId.New(), tenantId, provider, capability,
            externalAccountReference, accessTokenRef, refreshTokenRef,
            accessTokenExpiresAt, connectedByUserId, now, usesAppCalendar);
    }

    public void SetFlowOsCalendar(string calendarId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(calendarId);
        if (!UsesAppCalendar) throw new InvalidOperationException(IntegrationErrors.AccountNotConnected);
        FlowOsCalendarId = calendarId;
        UpdatedAt = now;
    }

    // #3173 — kept as a tested aggregate capability, but DisconnectExternalProviderHandler (its only
    // Application-layer caller) was deleted rather than wired: Revoke below is a strict superset of what
    // this method does (same field-clearing, plus RevokedAt + ExternalCredentialRevoked), and the only
    // case that would distinguish them — disconnect-to-reconnect-a-different-account without fully
    // revoking — has no UI. IntegrationsSettingsBody only ever offers Connect (not connected) or Revoke
    // (connected), so there is no state a non-revoking disconnect is reachable from. Revisit if a
    // reconnect-a-different-account flow is ever built.
    public void Disconnect(DateTimeOffset now)
    {
        if (!IsConnected) return;
        IsConnected = false;
        AccessTokenRef = string.Empty;
        RefreshTokenRef = null;
        UpdatedAt = now;
    }

    public void RefreshToken(string newAccessTokenRef, string? newRefreshTokenRef, DateTimeOffset? newExpiresAt, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newAccessTokenRef);
        if (!IsConnected) throw new InvalidOperationException(IntegrationErrors.AccountNotConnected);
        AccessTokenRef = newAccessTokenRef;
        if (newRefreshTokenRef is not null) RefreshTokenRef = newRefreshTokenRef;
        AccessTokenExpiresAt = newExpiresAt;
        CredentialVersion++;
        UpdatedAt = now;

        _domainEvents.Add(new ExternalCredentialRotated(Id, TenantId, Provider, Capability, CredentialVersion, now));
    }

    public void Revoke(DateTimeOffset now)
    {
        if (RevokedAt is not null) return;
        IsConnected = false;
        AccessTokenRef = string.Empty;
        RefreshTokenRef = null;
        RevokedAt = now;
        UpdatedAt = now;

        _domainEvents.Add(new ExternalCredentialRevoked(Id, TenantId, Provider, Capability, now));
    }
}

using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;
using FlowOS.Modules.Integrations.Domain.ValueObjects;

namespace FlowOS.Modules.Integrations.Domain.Entities;

public sealed class ExternalAccount : ITenantOwned
{
    public ExternalAccountId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public ExternalProvider Provider { get; private set; }
    public ExternalCapability Capability { get; private set; }

    /// <summary>Provider-issued account identifier (e.g. Google sub, Meta user ID).</summary>
    public string ExternalAccountReference { get; private set; } = string.Empty;

    /// <summary>Opaque token reference. Infrastructure is responsible for encryption at rest.</summary>
    public string AccessTokenRef { get; private set; } = string.Empty;

    /// <summary>Opaque refresh token reference. Null when provider does not issue refresh tokens.</summary>
    public string? RefreshTokenRef { get; private set; }

    public DateTimeOffset? AccessTokenExpiresAt { get; private set; }
    public bool IsConnected { get; private set; }
    public Guid ConnectedByUserId { get; private set; }
    public DateTimeOffset ConnectedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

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
        DateTimeOffset now)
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
        ConnectedByUserId = connectedByUserId;
        ConnectedAt = now;
        UpdatedAt = now;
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
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(externalAccountReference);
        ArgumentException.ThrowIfNullOrWhiteSpace(accessTokenRef);
        IntegrationErrors.ThrowIfProviderCapabilityMismatch(provider, capability);

        return new ExternalAccount(
            ExternalAccountId.New(), tenantId, provider, capability,
            externalAccountReference, accessTokenRef, refreshTokenRef,
            accessTokenExpiresAt, connectedByUserId, now);
    }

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
        UpdatedAt = now;
    }
}

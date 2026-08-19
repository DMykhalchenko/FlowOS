// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;
using FlowOS.Modules.Integrations.Domain.ValueObjects;

namespace FlowOS.Modules.Integrations.Domain.Entities;

public sealed class TenantIntegration : ITenantOwned
{
    public TenantIntegrationId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public ExternalProvider Provider { get; private set; }
    public ExternalCapability Capability { get; private set; }
    public IntegrationStatus Status { get; private set; }
    public bool IsEnabled { get; private set; }
    public DateTimeOffset? LastSyncAt { get; private set; }
    public string? LastError { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    private TenantIntegration() { } // for EF Core materialisation

    private TenantIntegration(
        TenantIntegrationId id,
        TenantId tenantId,
        ExternalProvider provider,
        ExternalCapability capability,
        Guid createdByUserId,
        DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        Provider = provider;
        Capability = capability;
        CreatedByUserId = createdByUserId;
        CreatedAt = now;
        UpdatedAt = now;
        Status = IntegrationStatus.Pending;
        IsEnabled = false;
    }

    public static TenantIntegration Create(
        TenantId tenantId,
        ExternalProvider provider,
        ExternalCapability capability,
        Guid createdByUserId,
        DateTimeOffset now)
    {
        IntegrationErrors.ThrowIfProviderCapabilityMismatch(provider, capability);
        return new TenantIntegration(TenantIntegrationId.New(), tenantId, provider, capability, createdByUserId, now);
    }

    public void Activate(DateTimeOffset now)
    {
        Status = IntegrationStatus.Active;
        IsEnabled = true;
        LastSyncAt = now;
        LastError = null;
        UpdatedAt = now;
    }

    public void Deactivate(DateTimeOffset now)
    {
        Status = IntegrationStatus.Inactive;
        IsEnabled = false;
        UpdatedAt = now;
    }

    public void RecordError(string error, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        Status = IntegrationStatus.Error;
        LastError = error;
        UpdatedAt = now;
    }
}

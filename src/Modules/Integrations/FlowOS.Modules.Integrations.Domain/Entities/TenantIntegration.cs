// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;
using FlowOS.Modules.Integrations.Domain.Events;
using FlowOS.Modules.Integrations.Domain.ValueObjects;

namespace FlowOS.Modules.Integrations.Domain.Entities;

public sealed class TenantIntegration : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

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

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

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

        _domainEvents.Add(new TenantIntegrationActivated(Id, TenantId, Provider, Capability, now));
    }

    public void Deactivate(DateTimeOffset now)
    {
        Status = IntegrationStatus.Inactive;
        IsEnabled = false;
        UpdatedAt = now;

        _domainEvents.Add(new TenantIntegrationDeactivated(Id, TenantId, Provider, Capability, now));
    }

    public void RecordError(string error, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        Status = IntegrationStatus.Error;
        LastError = error;
        UpdatedAt = now;

        _domainEvents.Add(new TenantIntegrationErrorRecorded(Id, TenantId, Provider, Capability, error, now));
    }

    // The connection is fine; the most recent capability-level sync attempt failed and is retrying
    // asynchronously (e.g. a calendar-event write). Reachable from Active or re-entrant from Degraded
    // itself (a further retry failing again must update the reason, not throw) — mirrors
    // MessengerPageConnection.MarkDegraded's precedent for the same "external connection degrading"
    // shape. A Pending/Inactive/Error integration has no sync in flight to degrade. Session publish must
    // never block on this: IsEnabled stays true throughout, matching the blueprint's "FlowOS state is
    // always authoritative" rule.
    public void MarkDegraded(string reason, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        if (Status != IntegrationStatus.Active && Status != IntegrationStatus.Degraded)
            throw new InvalidOperationException(IntegrationErrors.IntegrationNotActive);

        Status = IntegrationStatus.Degraded;
        LastError = reason;
        UpdatedAt = now;

        _domainEvents.Add(new TenantIntegrationDegraded(Id, TenantId, Provider, Capability, reason, now));
    }

    public void MarkRecovered(DateTimeOffset now)
    {
        if (Status != IntegrationStatus.Degraded)
            throw new InvalidOperationException(IntegrationErrors.IntegrationNotDegraded);

        Status = IntegrationStatus.Active;
        LastError = null;
        LastSyncAt = now;
        UpdatedAt = now;

        _domainEvents.Add(new TenantIntegrationRecovered(Id, TenantId, Provider, Capability, now));
    }
}

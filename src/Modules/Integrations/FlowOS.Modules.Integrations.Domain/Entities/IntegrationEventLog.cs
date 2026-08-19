// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Domain.Entities;

public sealed class IntegrationEventLog : ITenantOwned
{
    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public ExternalProvider Provider { get; private set; }
    public ExternalCapability Capability { get; private set; }
    public string EventType { get; private set; } = string.Empty;
    public string? IdempotencyKey { get; private set; }
    public string? ErrorCode { get; private set; }
    public string? Detail { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    private IntegrationEventLog() { } // for EF Core

    public static IntegrationEventLog Create(
        TenantId tenantId,
        ExternalProvider provider,
        ExternalCapability capability,
        string eventType,
        string? idempotencyKey,
        string? errorCode,
        string? detail,
        DateTimeOffset occurredAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        return new IntegrationEventLog
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Provider = provider,
            Capability = capability,
            EventType = eventType,
            IdempotencyKey = idempotencyKey,
            ErrorCode = errorCode,
            Detail = detail,
            OccurredAt = occurredAt
        };
    }
}

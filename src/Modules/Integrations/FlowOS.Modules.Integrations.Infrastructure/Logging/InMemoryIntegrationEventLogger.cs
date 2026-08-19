// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Infrastructure.Logging;

/// <summary>In-memory event logger for testing. Not for production use.</summary>
public sealed class InMemoryIntegrationEventLogger : IIntegrationEventLogger
{
    private readonly List<(TenantId TenantId, ExternalProvider Provider, ExternalCapability Capability, string EventType, string? IdempotencyKey, string? ErrorCode, string? Detail)> _log = [];

    public IReadOnlyList<(TenantId TenantId, ExternalProvider Provider, ExternalCapability Capability, string EventType, string? IdempotencyKey, string? ErrorCode, string? Detail)> Log => _log;

    public Task LogAsync(TenantId tenantId, ExternalProvider provider, ExternalCapability capability,
        string eventType, string? idempotencyKey, string? errorCode, string? detail,
        DateTimeOffset occurredAt, CancellationToken cancellationToken)
    {
        _log.Add((tenantId, provider, capability, eventType, idempotencyKey, errorCode, detail));
        return Task.CompletedTask;
    }

    public Task LogFailureAsync(TenantId tenantId, ExternalProvider provider, ExternalCapability capability,
        string errorCode, string detail, CancellationToken cancellationToken)
    {
        _log.Add((tenantId, provider, capability, "Failure", null, errorCode, detail));
        return Task.CompletedTask;
    }
}

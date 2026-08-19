// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;

namespace FlowOS.Modules.Integrations.Infrastructure.Logging;

public sealed class EfIntegrationEventLogger : IIntegrationEventLogger
{
    private readonly IntegrationsDbContext _db;

    public EfIntegrationEventLogger(IntegrationsDbContext db) => _db = db;

    public async Task LogAsync(
        TenantId tenantId, ExternalProvider provider, ExternalCapability capability,
        string eventType, string? idempotencyKey, string? errorCode, string? detail,
        DateTimeOffset occurredAt, CancellationToken cancellationToken)
    {
        var entry = IntegrationEventLog.Create(
            tenantId, provider, capability, eventType, idempotencyKey, errorCode, detail, occurredAt);
        _db.IntegrationEventLogs.Add(entry);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task LogFailureAsync(
        TenantId tenantId, ExternalProvider provider, ExternalCapability capability,
        string errorCode, string detail, CancellationToken cancellationToken)
        => LogAsync(tenantId, provider, capability, "Failure", null, errorCode, detail,
            DateTimeOffset.UtcNow, cancellationToken);
}

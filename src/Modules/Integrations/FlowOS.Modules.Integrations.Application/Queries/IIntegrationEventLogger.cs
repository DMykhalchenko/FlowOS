// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Application.Queries;

public interface IIntegrationEventLogger
{
    Task LogAsync(
        TenantId tenantId,
        ExternalProvider provider,
        ExternalCapability capability,
        string eventType,
        string? idempotencyKey,
        string? errorCode,
        string? detail,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken);

    Task LogFailureAsync(
        TenantId tenantId,
        ExternalProvider provider,
        ExternalCapability capability,
        string errorCode,
        string detail,
        CancellationToken cancellationToken);
}

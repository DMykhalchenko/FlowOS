// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Application.Queries;

public interface ITenantIntegrationRepository
{
    Task<IReadOnlyList<TenantIntegration>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<TenantIntegration?> FindAsync(TenantId tenantId, ExternalProvider provider, ExternalCapability capability, CancellationToken cancellationToken);
    Task AddAsync(TenantIntegration integration, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence;

public sealed class TenantIntegrationRepository : ITenantIntegrationRepository
{
    private readonly IntegrationsDbContext _db;

    public TenantIntegrationRepository(IntegrationsDbContext db) => _db = db;

    public Task<IReadOnlyList<TenantIntegration>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.TenantIntegrations
              .Where(i => i.TenantId == tenantId)
              .ToListAsync(cancellationToken)
              .ContinueWith(t => (IReadOnlyList<TenantIntegration>)t.Result, TaskScheduler.Default);

    public Task<TenantIntegration?> FindAsync(TenantId tenantId, ExternalProvider provider, ExternalCapability capability, CancellationToken cancellationToken)
        => _db.TenantIntegrations
              .FirstOrDefaultAsync(i => i.TenantId == tenantId && i.Provider == provider && i.Capability == capability, cancellationToken);

    public Task AddAsync(TenantIntegration integration, CancellationToken cancellationToken)
    {
        _db.TenantIntegrations.Add(integration);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

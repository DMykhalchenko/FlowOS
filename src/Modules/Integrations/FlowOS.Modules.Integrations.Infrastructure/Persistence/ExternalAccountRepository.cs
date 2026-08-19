// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence;

public sealed class ExternalAccountRepository : IExternalAccountRepository
{
    private readonly IntegrationsDbContext _db;

    public ExternalAccountRepository(IntegrationsDbContext db) => _db = db;

    public Task<ExternalAccount?> FindConnectedAsync(TenantId tenantId, ExternalProvider provider, ExternalCapability capability, CancellationToken cancellationToken)
        => _db.ExternalAccounts
              .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.Provider == provider && a.Capability == capability && a.IsConnected, cancellationToken);

    public Task<ExternalAccount?> FindAsync(TenantId tenantId, ExternalProvider provider, ExternalCapability capability, CancellationToken cancellationToken)
        => _db.ExternalAccounts
              .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.Provider == provider && a.Capability == capability, cancellationToken);

    public Task AddAsync(ExternalAccount account, CancellationToken cancellationToken)
    {
        _db.ExternalAccounts.Add(account);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

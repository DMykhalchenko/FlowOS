// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.Persistence;

public sealed class TenantFeedTokenRepository : ITenantFeedTokenRepository
{
    private readonly IntegrationsDbContext _db;

    public TenantFeedTokenRepository(IntegrationsDbContext db) => _db = db;

    public Task<TenantFeedToken?> FindAsync(TenantId tenantId, FeedKind kind, CancellationToken cancellationToken)
        => _db.TenantFeedTokens
              .FirstOrDefaultAsync(t => t.TenantId == tenantId && t.Kind == kind, cancellationToken);

    public Task<TenantFeedToken?> FindByValueAsync(FeedTokenValue tokenValue, CancellationToken cancellationToken)
        => _db.TenantFeedTokens
              .FirstOrDefaultAsync(t => t.TokenValue == tokenValue, cancellationToken);

    public Task AddAsync(TenantFeedToken token, CancellationToken cancellationToken)
    {
        _db.TenantFeedTokens.Add(token);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

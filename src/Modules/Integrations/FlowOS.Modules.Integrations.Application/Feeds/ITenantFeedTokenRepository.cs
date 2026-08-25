// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;

namespace FlowOS.Modules.Integrations.Application.Feeds;

public interface ITenantFeedTokenRepository
{
    Task<TenantFeedToken?> FindAsync(TenantId tenantId, FeedKind kind, CancellationToken cancellationToken);
    Task AddAsync(TenantFeedToken token, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

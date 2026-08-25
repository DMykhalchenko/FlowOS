// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Entities;

namespace FlowOS.Modules.Integrations.Application.Queries;

public interface ITenantFeedTokenRepository
{
    Task<TenantFeedToken?> FindAsync(TenantId tenantId, FeedKind kind, CancellationToken cancellationToken);

    // TRC-ICAL-FEED-001 (#4405) — the public feed endpoint's only way in: it has nothing but the opaque
    // token from the URL, never a TenantId. INV-INT-007's uniqueness index makes this a single-row lookup.
    Task<TenantFeedToken?> FindByValueAsync(FeedTokenValue tokenValue, CancellationToken cancellationToken);

    Task AddAsync(TenantFeedToken token, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

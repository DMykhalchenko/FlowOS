// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Aggregates;

namespace FlowOS.Modules.Notifications.Application.Queries;

// One defaults row per tenant (#2863), so every lookup is by TenantId. A tenant that has never set its
// defaults has no row — FindAsync returns null and the caller falls back to the taxonomy's own default.
public interface ITenantNotificationDefaultsRepository
{
    Task<TenantNotificationDefaults?> FindAsync(TenantId tenantId, CancellationToken cancellationToken);

    Task AddAsync(TenantNotificationDefaults defaults, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class TenantNotificationDefaultsRepository : ITenantNotificationDefaultsRepository
{
    private readonly NotificationsDbContext _db;

    public TenantNotificationDefaultsRepository(NotificationsDbContext db) => _db = db;

    public Task<TenantNotificationDefaults?> FindAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.TenantNotificationDefaults.FirstOrDefaultAsync(d => d.TenantId == tenantId, cancellationToken);

    public Task AddAsync(TenantNotificationDefaults defaults, CancellationToken cancellationToken)
    {
        _db.TenantNotificationDefaults.Add(defaults);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}

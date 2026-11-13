// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Messenger.Infrastructure.Persistence;

internal sealed class MessengerPageConnectionRepository : IMessengerPageConnectionRepository
{
    private readonly MessengerDbContext _context;

    public MessengerPageConnectionRepository(MessengerDbContext context) => _context = context;

    public Task<MessengerPageConnection?> FindAsync(
        TenantId tenantId, MetaPageId pageId, MessengerSurface surface, CancellationToken cancellationToken) =>
        _context.MessengerPageConnections
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.PageId == pageId && c.Surface == surface, cancellationToken);

    public Task<MessengerPageConnection?> FindConnectedByTenantAsync(
        TenantId tenantId, MessengerSurface surface, CancellationToken cancellationToken) =>
        _context.MessengerPageConnections
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Surface == surface
                && c.Status != MessengerPageConnectionStatus.Disconnected, cancellationToken);

    public async Task<IReadOnlyList<MessengerPageConnection>> ListLiveByTenantAsync(
        TenantId tenantId, MessengerSurface surface, CancellationToken cancellationToken) =>
        await _context.MessengerPageConnections
            .Where(c => c.TenantId == tenantId && c.Surface == surface && c.Status != MessengerPageConnectionStatus.Disconnected)
            .ToListAsync(cancellationToken);

    // Tenant is not yet known — see the interface's comment for why this is the one legitimate
    // cross-tenant query. A Page/IG account id is globally unique to Meta, so at most one live
    // connection can match regardless of tenant.
    public Task<MessengerPageConnection?> FindByPageIdAcrossTenantsAsync(
        MetaPageId pageId, MessengerSurface surface, CancellationToken cancellationToken) =>
        _context.MessengerPageConnections
            .FirstOrDefaultAsync(c => c.PageId == pageId && c.Surface == surface
                && c.Status != MessengerPageConnectionStatus.Disconnected, cancellationToken);

    public async Task AddAsync(MessengerPageConnection connection, CancellationToken cancellationToken) =>
        await _context.MessengerPageConnections.AddAsync(connection, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        _context.SaveChangesAsync(cancellationToken);
}

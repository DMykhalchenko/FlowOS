// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Messenger.Infrastructure.Persistence;

internal sealed class MessengerIdentityBindingRepository : IMessengerIdentityBindingRepository
{
    private readonly MessengerDbContext _context;

    public MessengerIdentityBindingRepository(MessengerDbContext context) => _context = context;

    public Task<MessengerIdentityBinding?> FindAsync(
        TenantId tenantId, MetaPageId pageId, MessengerSurface surface, string pageScopedUserId,
        CancellationToken cancellationToken) =>
        _context.MessengerIdentityBindings
            .FirstOrDefaultAsync(b => b.TenantId == tenantId && b.PageId == pageId
                && b.Surface == surface && b.PageScopedUserId == pageScopedUserId, cancellationToken);

    public Task<MessengerIdentityBinding?> FindActiveByActorIdAsync(
        TenantId tenantId, PlatformActorId actorId, MetaPageId pageId, MessengerSurface surface,
        CancellationToken cancellationToken) =>
        _context.MessengerIdentityBindings
            .FirstOrDefaultAsync(b => b.TenantId == tenantId && b.ActorId == actorId
                && b.PageId == pageId && b.Surface == surface
                && b.Status == MessengerBindingStatus.Active, cancellationToken);

    public async Task<IReadOnlyList<MessengerIdentityBinding>> FindAllForActorAsync(
        TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken) =>
        await _context.MessengerIdentityBindings
            .Where(b => b.TenantId == tenantId && b.ActorId == actorId)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(MessengerIdentityBinding binding, CancellationToken cancellationToken) =>
        await _context.MessengerIdentityBindings.AddAsync(binding, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        _context.SaveChangesAsync(cancellationToken);
}

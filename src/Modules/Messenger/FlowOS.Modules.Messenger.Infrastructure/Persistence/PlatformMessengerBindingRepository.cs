// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Messenger.Infrastructure.Persistence;

internal sealed class PlatformMessengerBindingRepository : IPlatformMessengerBindingRepository
{
    private readonly MessengerDbContext _context;

    public PlatformMessengerBindingRepository(MessengerDbContext context) => _context = context;

    public Task<PlatformMessengerBinding?> FindByCodeAsync(string code, CancellationToken cancellationToken) =>
        _context.PlatformMessengerBindings.FirstOrDefaultAsync(b => b.Code == code, cancellationToken);

    public Task<PlatformMessengerBinding?> FindActiveByActorAsync(
        PlatformActorId actorId, MessengerSurface surface, CancellationToken cancellationToken) =>
        _context.PlatformMessengerBindings.FirstOrDefaultAsync(
            b => b.ActorId == actorId && b.Surface == surface
                && b.Status == PlatformMessengerBindingStatus.Active, cancellationToken);

    public Task<PlatformMessengerBinding?> FindUsableByPsidAsync(
        MetaPageId pageId, MessengerSurface surface, string pageScopedUserId, CancellationToken cancellationToken) =>
        _context.PlatformMessengerBindings.FirstOrDefaultAsync(
            b => b.PageId == pageId && b.Surface == surface && b.PageScopedUserId == pageScopedUserId
                && (b.Status == PlatformMessengerBindingStatus.Active
                    || b.Status == PlatformMessengerBindingStatus.Failed), cancellationToken);

    public async Task<IReadOnlyList<PlatformMessengerBinding>> FindLiveForActorAsync(
        PlatformActorId actorId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await _context.PlatformMessengerBindings
            .Where(b => b.ActorId == actorId && b.Status != PlatformMessengerBindingStatus.Revoked
                && (b.Status != PlatformMessengerBindingStatus.Pending || b.ExpiresAtUtc >= now))
            .OrderByDescending(b => b.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PlatformMessengerBinding>> FindAllForActorAsync(
        PlatformActorId actorId, CancellationToken cancellationToken) =>
        await _context.PlatformMessengerBindings
            .Where(b => b.ActorId == actorId)
            .OrderByDescending(b => b.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(PlatformMessengerBinding binding, CancellationToken cancellationToken) =>
        await _context.PlatformMessengerBindings.AddAsync(binding, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        _context.SaveChangesAsync(cancellationToken);

    public void DiscardUnsavedChanges() => _context.ChangeTracker.Clear();
}

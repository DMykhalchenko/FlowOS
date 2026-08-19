// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence;

internal sealed class TelegramIdentityBindingRepository : ITelegramIdentityBindingRepository
{
    private readonly TelegramDbContext _context;

    public TelegramIdentityBindingRepository(TelegramDbContext context) => _context = context;

    public Task<TelegramIdentityBinding?> FindAsync(TenantId tenantId, long telegramUserId, CancellationToken cancellationToken) =>
        _context.TelegramIdentityBindings
            .FirstOrDefaultAsync(b => b.TenantId == tenantId && b.TelegramUserId == telegramUserId, cancellationToken);

    public Task<TelegramIdentityBinding?> FindActiveByActorIdAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken) =>
        _context.TelegramIdentityBindings
            .FirstOrDefaultAsync(b => b.TenantId == tenantId
                && b.ActorId == actorId
                && b.Status == TelegramBindingStatus.Active, cancellationToken);

    public async Task AddAsync(TelegramIdentityBinding binding, CancellationToken cancellationToken) =>
        await _context.TelegramIdentityBindings.AddAsync(binding, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        _context.SaveChangesAsync(cancellationToken);
}

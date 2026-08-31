// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence;

internal sealed class PlatformTelegramBindingRepository : IPlatformTelegramBindingRepository
{
    private readonly TelegramDbContext _db;

    public PlatformTelegramBindingRepository(TelegramDbContext db) => _db = db;

    public async Task AddAsync(PlatformTelegramBinding binding, CancellationToken cancellationToken)
        => await _db.PlatformTelegramBindings.AddAsync(binding, cancellationToken).ConfigureAwait(false);

    public Task<PlatformTelegramBinding?> FindByCodeAsync(string code, CancellationToken cancellationToken)
        => _db.PlatformTelegramBindings.FirstOrDefaultAsync(b => b.Code == code, cancellationToken);

    // Ordered by activation, newest first — see the port's own note. Without the ordering this returns
    // "some binding this account once had", which is a different question from "who is this account".
    public Task<PlatformTelegramBinding?> FindActiveByTelegramUserIdAsync(
        long telegramUserId, CancellationToken cancellationToken)
        => _db.PlatformTelegramBindings
            .Where(b => b.TelegramUserId == telegramUserId && b.ActivatedAtUtc != null && b.RevokedAtUtc == null)
            .OrderByDescending(b => b.ActivatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<PlatformTelegramBinding>> ListActiveByActorAsync(
        PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.PlatformTelegramBindings
            .Where(b => b.ActorId == actorId && b.ActivatedAtUtc != null && b.RevokedAtUtc == null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

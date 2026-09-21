// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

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
            // Newest activation first. Unordered until #5292: harmless while the only caller revoked the
            // whole list, and NOT harmless once callers began taking the first row to send a sign-in or
            // recovery code to (#5290/#5292) — two active rows would then pick a Telegram account by
            // whatever order Postgres returned. Ordered here rather than at each call site so the two
            // cannot disagree, which they already did.
            .OrderByDescending(b => b.ActivatedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<bool> HasActiveBindingAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _db.PlatformTelegramBindings
            .AnyAsync(b => b.ActorId == actorId && b.ActivatedAtUtc != null && b.RevokedAtUtc == null, cancellationToken);

    // #5991 — the handlers ask FindActiveByTelegramUserIdAsync first, but that check-then-write is not
    // atomic; ux_platform_telegram_bindings_active_user is what refuses the second of two racing
    // activations. Surfaced as the typed domain error, never the raw 23505.
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "ux_platform_telegram_bindings_active_user" })
        {
            throw new InvalidOperationException(PlatformTelegramBinding.TelegramAccountAlreadyBoundKey, ex);
        }
    }
}

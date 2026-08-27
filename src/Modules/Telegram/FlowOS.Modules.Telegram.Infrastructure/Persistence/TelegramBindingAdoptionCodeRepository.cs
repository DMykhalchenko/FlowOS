// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence;

internal sealed class TelegramBindingAdoptionCodeRepository : ITelegramBindingAdoptionCodeRepository
{
    private readonly TelegramDbContext _context;

    public TelegramBindingAdoptionCodeRepository(TelegramDbContext context) => _context = context;

    // Scoped by tenant, always: a code minted by one studio's bot must not adopt a binding in another.
    public Task<TelegramBindingAdoptionCode?> FindByCodeAsync(
        TenantId tenantId, string code, CancellationToken cancellationToken) =>
        _context.TelegramBindingAdoptionCodes
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Code == code, cancellationToken);

    public Task<TelegramBindingAdoptionCode?> FindRedeemableForTelegramUserAsync(
        TenantId tenantId, long telegramUserId, DateTimeOffset now, CancellationToken cancellationToken) =>
        _context.TelegramBindingAdoptionCodes
            .Where(c => c.TenantId == tenantId
                && c.TelegramUserId == telegramUserId
                && c.ConsumedAtUtc == null
                && c.ExpiresAtUtc > now)
            .OrderByDescending(c => c.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(TelegramBindingAdoptionCode code, CancellationToken cancellationToken) =>
        await _context.TelegramBindingAdoptionCodes.AddAsync(code, cancellationToken).ConfigureAwait(false);

    public async Task<bool> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // The xmin token didn't match — another Consume() on this row won the race between our read
            // and our write. Not an error: the caller treats this exactly like "already consumed".
            return false;
        }
    }
}

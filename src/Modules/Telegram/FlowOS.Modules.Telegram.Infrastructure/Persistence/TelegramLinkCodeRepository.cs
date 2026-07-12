using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Telegram.Infrastructure.Persistence;

internal sealed class TelegramLinkCodeRepository : ITelegramLinkCodeRepository
{
    private readonly TelegramDbContext _context;

    public TelegramLinkCodeRepository(TelegramDbContext context) => _context = context;

    // Scoped by tenant, always: a code minted in one studio must not bind a person in another.
    public Task<TelegramLinkCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken cancellationToken) =>
        _context.TelegramLinkCodes
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Code == code, cancellationToken);

    public Task<TelegramLinkCode?> FindRedeemableForClientAsync(
        TenantId tenantId, Guid clientId, DateTimeOffset now, CancellationToken cancellationToken) =>
        _context.TelegramLinkCodes
            .Where(c => c.TenantId == tenantId
                && c.ClientId == clientId
                && c.ConsumedAtUtc == null
                && c.ExpiresAtUtc > now)
            .OrderByDescending(c => c.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(TelegramLinkCode linkCode, CancellationToken cancellationToken) =>
        await _context.TelegramLinkCodes.AddAsync(linkCode, cancellationToken).ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        _context.SaveChangesAsync(cancellationToken);
}

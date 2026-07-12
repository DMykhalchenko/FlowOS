using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Queries;

public interface ITelegramLinkCodeRepository
{
    Task<TelegramLinkCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken cancellationToken);

    // A code this person already has, still unused and still in date. Reused rather than minting another
    // on every render of the settings page — a live credential per page view is a pile of live
    // credentials, and each one is another chance to leak (#2570).
    Task<TelegramLinkCode?> FindRedeemableForClientAsync(
        TenantId tenantId, Guid clientId, DateTimeOffset now, CancellationToken cancellationToken);
    Task AddAsync(TelegramLinkCode linkCode, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

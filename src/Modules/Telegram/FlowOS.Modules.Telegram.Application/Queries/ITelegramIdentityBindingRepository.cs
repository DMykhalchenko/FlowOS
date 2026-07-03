using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Queries;

public interface ITelegramIdentityBindingRepository
{
    Task<TelegramIdentityBinding?> FindAsync(TenantId tenantId, long telegramUserId, CancellationToken cancellationToken);
    Task<TelegramIdentityBinding?> FindActiveByClientIdAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    Task AddAsync(TelegramIdentityBinding binding, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

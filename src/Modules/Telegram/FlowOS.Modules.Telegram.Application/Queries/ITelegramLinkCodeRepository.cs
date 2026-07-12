using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Queries;

public interface ITelegramLinkCodeRepository
{
    Task<TelegramLinkCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken cancellationToken);
    Task AddAsync(TelegramLinkCode linkCode, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

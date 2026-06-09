using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application;

public interface ITelegramUpdateHandler
{
    bool CanHandle(TelegramUpdate update);
    Task HandleAsync(TenantId tenantId, TelegramUpdate update, CancellationToken cancellationToken);
}

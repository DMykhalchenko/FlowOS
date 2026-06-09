using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application;

public interface INotificationSender
{
    Task SendAsync(TenantId tenantId, long chatId, string templateKey, string locale, CancellationToken cancellationToken);
}

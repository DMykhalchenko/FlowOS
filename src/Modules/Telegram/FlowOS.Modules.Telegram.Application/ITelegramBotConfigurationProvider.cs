// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application;

public interface ITelegramBotConfigurationProvider
{
    Task<TelegramBotConfiguration?> GetByWebhookTokenAsync(string webhookToken, CancellationToken cancellationToken);
    Task<TelegramBotConfiguration?> GetByTenantIdAsync(TenantId tenantId, CancellationToken cancellationToken);
}

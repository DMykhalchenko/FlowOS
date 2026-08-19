// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Ports;

public interface ITelegramBotConfigRepository
{
    Task<TelegramBotConfig?> FindByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task AddAsync(TelegramBotConfig config, CancellationToken cancellationToken);
    Task SaveAsync(CancellationToken cancellationToken);
}

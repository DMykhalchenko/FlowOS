// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application;

public interface ITelegramDeduplicationStore
{
    Task<bool> IsDuplicateAsync(TenantId tenantId, long updateId, CancellationToken cancellationToken);
    Task MarkProcessedAsync(TenantId tenantId, long updateId, CancellationToken cancellationToken);
}

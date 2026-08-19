// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Queries;

public interface ITelegramIdentityBindingRepository
{
    Task<TelegramIdentityBinding?> FindAsync(TenantId tenantId, long telegramUserId, CancellationToken cancellationToken);

    // By the PERSON, not by their CRM client (#2671) — the lookup a teacher or a host can also answer.
    Task<TelegramIdentityBinding?> FindActiveByActorIdAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken);

    Task AddAsync(TelegramIdentityBinding binding, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

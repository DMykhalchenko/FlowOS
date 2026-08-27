// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Ports;

public interface ITelegramBindingAdoptionCodeRepository
{
    Task<TelegramBindingAdoptionCode?> FindByCodeAsync(
        TenantId tenantId, string code, CancellationToken cancellationToken);

    // A code this Telegram account already has, still unused and still in date — mirrors
    // ITelegramLinkCodeRepository's reuse pattern (#2570): a second bare /start from the same account
    // hands back the same live code rather than minting another live credential every time.
    Task<TelegramBindingAdoptionCode?> FindRedeemableForTelegramUserAsync(
        TenantId tenantId, long telegramUserId, DateTimeOffset now, CancellationToken cancellationToken);

    Task AddAsync(TelegramBindingAdoptionCode code, CancellationToken cancellationToken);

    // Same optimistic-concurrency contract as ITelegramLinkCodeRepository.SaveChangesAsync (#2591): false
    // means a truly simultaneous Consume() lost the race and must be treated exactly like "already used".
    Task<bool> SaveChangesAsync(CancellationToken cancellationToken);
}

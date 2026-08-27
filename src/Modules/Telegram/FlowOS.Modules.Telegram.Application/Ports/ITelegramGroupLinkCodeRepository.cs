// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Ports;

public interface ITelegramGroupLinkCodeRepository
{
    Task<TelegramGroupLinkCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken cancellationToken);

    // A code this host already has, still unused and still in date — mirrors ITelegramLinkCodeRepository's
    // reuse pattern (#2570): reopening Studio Telegram settings hands back the same live code rather than
    // minting another live credential on every render.
    Task<TelegramGroupLinkCode?> FindRedeemableForActorAsync(
        TenantId tenantId, PlatformActorId actorId, DateTimeOffset now, CancellationToken cancellationToken);

    Task AddAsync(TelegramGroupLinkCode linkCode, CancellationToken cancellationToken);

    // Same optimistic-concurrency contract as ITelegramLinkCodeRepository.SaveChangesAsync (#2591): false
    // means a truly simultaneous Consume() lost the race and must be treated exactly like "already used" —
    // this runs inside a bot webhook Telegram will happily redeliver.
    Task<bool> SaveChangesAsync(CancellationToken cancellationToken);
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Queries;

public interface ITelegramLinkCodeRepository
{
    Task<TelegramLinkCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken cancellationToken);

    // A code this person already has, still unused and still in date. Reused rather than minting another
    // on every render of the settings page — a live credential per page view is a pile of live
    // credentials, and each one is another chance to leak (#2570).
    Task<TelegramLinkCode?> FindRedeemableForActorAsync(
        TenantId tenantId, PlatformActorId actorId, DateTimeOffset now, CancellationToken cancellationToken);
    Task AddAsync(TelegramLinkCode linkCode, CancellationToken cancellationToken);

    // Returns false on a lost optimistic-concurrency race (#2591): two truly simultaneous Consume()
    // calls both pass the in-memory check, but only one write can match the row's concurrency token.
    // The caller treats false exactly like "already consumed" — it must never surface as an exception
    // from a bot webhook that Telegram will happily redeliver.
    Task<bool> SaveChangesAsync(CancellationToken cancellationToken);
}

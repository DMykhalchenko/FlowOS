// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Entities;

namespace FlowOS.Modules.Messenger.Application.Queries;

public interface IMessengerLinkCodeRepository
{
    Task<MessengerLinkCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken cancellationToken);

    // A code this person already has for this surface, still unused and still in date. Reused rather
    // than minting another on every render of the settings row — a live credential per page view is a
    // pile of live credentials, and each one is another chance to leak (mirrors Telegram, #2570).
    Task<MessengerLinkCode?> FindRedeemableForActorAsync(
        TenantId tenantId, PlatformActorId actorId, MessengerSurface surface, DateTimeOffset now,
        CancellationToken cancellationToken);

    Task AddAsync(MessengerLinkCode linkCode, CancellationToken cancellationToken);

    // Returns false on a lost optimistic-concurrency race: two truly simultaneous Consume() calls both
    // pass the in-memory check, but only one write can match the row's concurrency token. The caller
    // treats false exactly like "already consumed" — it must never surface as an exception from an
    // inbound webhook that Meta will happily redeliver.
    Task<bool> SaveChangesAsync(CancellationToken cancellationToken);
}

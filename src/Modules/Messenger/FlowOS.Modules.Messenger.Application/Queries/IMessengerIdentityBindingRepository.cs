// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Application.Queries;

public interface IMessengerIdentityBindingRepository
{
    Task<MessengerIdentityBinding?> FindAsync(
        TenantId tenantId, MetaPageId pageId, MessengerSurface surface, string pageScopedUserId,
        CancellationToken cancellationToken);

    // By the PERSON, not by a CRM client — same discipline as Telegram post-ADR-0016.
    Task<MessengerIdentityBinding?> FindActiveByActorIdAsync(
        TenantId tenantId, PlatformActorId actorId, MetaPageId pageId, MessengerSurface surface,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<MessengerIdentityBinding>> FindAllForActorAsync(
        TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken);

    Task AddAsync(MessengerIdentityBinding binding, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

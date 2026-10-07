// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Application.Queries;

// #7121 / DEC-167 — keyed on the PERSON, never on a tenant: a platform binding has none.
public interface IPlatformMessengerBindingRepository
{
    Task<PlatformMessengerBinding?> FindByCodeAsync(string code, CancellationToken cancellationToken);

    Task<PlatformMessengerBinding?> FindActiveByActorAsync(
        PlatformActorId actorId, MessengerSurface surface, CancellationToken cancellationToken);

    Task<PlatformMessengerBinding?> FindActiveByPsidAsync(
        MetaPageId pageId, MessengerSurface surface, string pageScopedUserId, CancellationToken cancellationToken);

    // Every non-revoked row for the person, newest first — the settings read model and the set a new
    // activation supersedes.
    Task<IReadOnlyList<PlatformMessengerBinding>> FindLiveForActorAsync(
        PlatformActorId actorId, CancellationToken cancellationToken);

    Task AddAsync(PlatformMessengerBinding binding, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

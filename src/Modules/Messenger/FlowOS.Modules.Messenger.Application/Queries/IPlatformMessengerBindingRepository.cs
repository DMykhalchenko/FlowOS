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

    // Active OR Failed: an inbound message from a Failed binding's PSID recovers it, so the webhook must be
    // able to find that row.
    Task<PlatformMessengerBinding?> FindUsableByPsidAsync(
        MetaPageId pageId, MessengerSurface surface, string pageScopedUserId, CancellationToken cancellationToken);

    // Every row that still means something for the person, newest first — the settings read model and the
    // set a new activation supersedes. Revoked rows and Pending rows whose code has expired are not live.
    Task<IReadOnlyList<PlatformMessengerBinding>> FindLiveForActorAsync(
        PlatformActorId actorId, DateTimeOffset now, CancellationToken cancellationToken);

    // Every row the person has, including revoked and expired ones — the badge projection needs «відкликано».
    Task<IReadOnlyList<PlatformMessengerBinding>> FindAllForActorAsync(
        PlatformActorId actorId, CancellationToken cancellationToken);

    // SUPERSEDING: the partial unique indexes are checked per statement and EF does not order the UPDATEs of
    // one SaveChanges, so revoking the old Active row and activating the new one in the SAME save can fail
    // on the unique index. Callers revoke and SaveChangesAsync FIRST, then activate and save again.
    Task AddAsync(PlatformMessengerBinding binding, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);

    // Drops every pending, unsaved change after a failed save: the failed entities stay tracked in the
    // scoped context, and the next SaveChanges would retry them (and the outbox rows riding with them).
    void DiscardUnsavedChanges();
}

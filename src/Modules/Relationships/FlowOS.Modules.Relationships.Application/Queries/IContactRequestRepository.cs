// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

// DEC-422 (#11042). Platform-scoped like CollaborationRecommendation: every read is scoped to the person asked or to the pair (asker, person) — the equivalent of tenant isolation. The right of an asker to ask or to read is
// proved by the Web client before any of these is called; Relationships knows no tenant.
public interface IContactRequestRepository
{
    Task<ContactRequest?> FindAsync(ContactRequestId id, CancellationToken cancellationToken);

    // One open request at most per (asker, person). The partial unique index holds it race-proof; this is the handler's first check.
    Task<bool> HasOpenAsync(ContactAskerRef asker, PlatformActorId student, CancellationToken cancellationToken);

    // The answer time of the latest DECLINED request of the pair, or null — what ContactRequest.EnsureMayAsk is given.
    Task<DateTimeOffset?> GetLastDeclinedAtAsync(ContactAskerRef asker, PlatformActorId student, CancellationToken cancellationToken);

    // The newest request of the pair in any status, read-only: what the asker's button is derived from.
    Task<ContactRequest?> GetLatestForPairAsync(ContactAskerRef asker, PlatformActorId student, CancellationToken cancellationToken);

    // The open requests whose time has run out (ContactRequest.ExpiresAfter), oldest first, tracked — what the expiry sweep closes. A bounded batch per call.
    Task<IReadOnlyList<ContactRequest>> GetOpenDueAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken);

    // Commits one row of the sweep. False when the person answered it while the sweep held it: the row is dropped from the context and left as answered, nothing else is rolled back.
    Task<bool> TrySaveConcurrentlyAsync(ContactRequest request, CancellationToken cancellationToken);

    // Every row the requester pressed, in any status. Tracked — an account erasure anonymises them.
    Task<IReadOnlyList<ContactRequest>> GetTrackedForRequesterAsync(PlatformActorId requester, CancellationToken cancellationToken);

    Task AddAsync(ContactRequest request, CancellationToken cancellationToken);

    // Raises relationships.contact_ask_already_open when the partial unique index refuses the write (a lost race) and relationships.contact_ask_not_open when another writer answered the same request first.
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

// TRC-INTEREST-001 (#6232). Every read is scoped to an actor — the student who sent a request or the
// practitioner it is addressed to — which is the platform-scoped equivalent of tenant isolation.
public interface ISessionInterestRequestRepository
{
    Task<SessionInterestRequest?> FindAsync(SessionInterestRequestId id, CancellationToken cancellationToken);

    // INV-REL-008 — the application half of the dedup rule; the partial unique index is the other half.
    Task<bool> HasOpenForWindowAsync(
        PlatformActorId student, PlatformActorId practitioner, RequestedWindow window, CancellationToken cancellationToken);

    // INV-REL-010.
    Task<int> CountOpenAsync(PlatformActorId student, PlatformActorId practitioner, CancellationToken cancellationToken);

    Task<IReadOnlyList<SessionInterestRequest>> GetOpenForPractitionerAsync(PlatformActorId practitioner, CancellationToken cancellationToken);
    // Addressed requests with a date only (#12147 layer 2b) — the lists that read this show one; «Мої запити» is layer 4.
    Task<IReadOnlyList<SessionInterestRequest>> GetForStudentAsync(PlatformActorId student, CancellationToken cancellationToken);

    // Every Open request of the student, addressed or not, tracked — the «Шукаю» command finds a duplicate among them and counts
    // the live ones (D52-X63e). At most MaxLivePerStudent plus the due ones not yet swept, so a small read.
    Task<IReadOnlyList<SessionInterestRequest>> GetOpenOfStudentAsync(PlatformActorId student, CancellationToken cancellationToken);

    // «Мої запити» (#12147): the student's «Шукаю» requests (no Window), every status but Withdrawn, newest first, at most MaxSeekListed.
    Task<IReadOnlyList<SessionInterestRequest>> GetSeekOfStudentAsync(PlatformActorId student, CancellationToken cancellationToken);

    Task AddAsync(SessionInterestRequest request, CancellationToken cancellationToken);

    // The expiry sweep (#6234, D52-X63a): Open requests sent at least SessionInterestRequest.ExpiresAfter ago, oldest
    // first, bounded. Tracked — the sweep mutates them.
    Task<IReadOnlyList<SessionInterestRequest>> GetOpenDueAsync(
        DateTimeOffset now, int batchSize, CancellationToken cancellationToken);

    // Commits ONE request's transition and answers false — instead of throwing — when another writer
    // resolved the same row first (its xmin no longer matches). The loser's outbox rows are discarded with it,
    // so a request that two writers race to close raises its event exactly once.
    Task<bool> TrySaveConcurrentlyAsync(SessionInterestRequest request, CancellationToken cancellationToken);

    // Raises relationships.duplicate_interest_request when the dedup index refuses the write (a lost race).
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

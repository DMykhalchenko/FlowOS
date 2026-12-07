// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Modules.Leasing.Application.Queries;

// «Шукаю», kind 3 (D52-X63b, #12320). A request belongs to a person, so a read by owner names the teacher; the host-side reads by city
// arrive with layer 3.
public interface IHallSeekRepository
{
    // Tracked, in the teacher's own scope: a request of another teacher is not found.
    Task<HallSeekRequest?> FindAsync(PlatformActorId teacher, HallSeekRequestId id, CancellationToken cancellationToken);

    // The teacher's Open request, tracked — the application half of «at most one active per teacher»; the partial unique index is the
    // other half. A request past its expiry that the sweep has not reached yet still counts as open here.
    Task<HallSeekRequest?> FindOpenAsync(PlatformActorId teacher, CancellationToken cancellationToken);

    Task AddAsync(HallSeekRequest request, CancellationToken cancellationToken);

    // The expiry sweep: Open requests whose expiry has passed, oldest first, bounded. Tracked — the sweep mutates them.
    Task<IReadOnlyList<HallSeekRequest>> GetOpenDueAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken);

    // Commits ONE request's transition and answers false when another writer resolved the same row first (its xmin no longer matches).
    Task<bool> TrySaveConcurrentlyAsync(HallSeekRequest request, CancellationToken cancellationToken);

    // Raises hall_seek.already_open when the unique index refuses the write (a lost race).
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

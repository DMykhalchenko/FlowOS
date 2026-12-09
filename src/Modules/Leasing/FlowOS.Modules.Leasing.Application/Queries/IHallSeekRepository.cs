// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Modules.Leasing.Application.Queries;

// «Шукаю», kind 3 (D52-X63b, #12320). A request belongs to a person, so a read by owner names the teacher; the host-side read by city is
// ListOpenInCitiesAsync (layer 3).
public interface IHallSeekRepository
{
    // Tracked, in the teacher's own scope: a request of another teacher is not found.
    Task<HallSeekRequest?> FindAsync(PlatformActorId teacher, HallSeekRequestId id, CancellationToken cancellationToken);

    // The teacher's Open request, tracked — the application half of «at most one active per teacher»; the partial unique index is the
    // other half. A request past its expiry that the sweep has not reached yet still counts as open here.
    Task<HallSeekRequest?> FindOpenAsync(PlatformActorId teacher, CancellationToken cancellationToken);

    // The teacher's most recently published request in any status, not tracked — the form of a new one starts from it (D52-X63t).
    Task<HallSeekRequest?> FindLatestAsync(PlatformActorId teacher, CancellationToken cancellationToken);

    Task AddAsync(HallSeekRequest request, CancellationToken cancellationToken);

    // The expiry sweep: Open requests whose expiry has passed, oldest first, bounded. Tracked — the sweep mutates them.
    Task<IReadOnlyList<HallSeekRequest>> GetOpenDueAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken);

    // The sweep, second half (D52-X63x (4)): Open requests whose notice names a freed window that has now ended, with that end, oldest window first, bounded. Tracked.
    Task<IReadOnlyList<(HallSeekRequest Request, DateTimeOffset WindowEndUtc)>> GetOpenWindowPassedAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken);

    // The teacher's most recently published request in any status, TRACKED — a refused rental reopens it when it is the Booked one.
    Task<HallSeekRequest?> FindLatestTrackedAsync(PlatformActorId teacher, CancellationToken cancellationToken);

    // The host side: Open requests not past their expiry in the given catalogue cities, newest first, bounded. Not tracked — a host only reads.
    Task<IReadOnlyList<HallSeekRequest>> ListOpenInCitiesAsync(IReadOnlyCollection<string> citySlugs, DateTimeOffset now, int take, CancellationToken cancellationToken);

    // A request by id, whoever sent it, not tracked — a host answering it reads it and writes only its own offer. Null when it does not exist.
    Task<HallSeekRequest?> FindByIdAsync(HallSeekRequestId id, CancellationToken cancellationToken);

    // Whether the teacher has a request open now or sent since `since` (a withdrawn one still counts inside the window) — what shows them the switch «Зали, які ви шукали» (D52-X63s).
    Task<bool> HasRequestSinceAsync(PlatformActorId teacher, DateTimeOffset since, CancellationToken cancellationToken);

    // Commits ONE request's transition and answers false when another writer resolved the same row first (its xmin no longer matches).
    Task<bool> TrySaveConcurrentlyAsync(HallSeekRequest request, CancellationToken cancellationToken);

    // Raises hall_seek.already_open when the unique index refuses the write (a lost race).
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

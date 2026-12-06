// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

// «Шукаю», kind 2 (D52-X63c, #12156). A request belongs to a space, so every request read names the tenant; a response is found by the
// request and the teacher, which are enough to scope it.
public interface ITeacherSeekRepository
{
    // Tracked, in the space's own scope: a request of another space is not found.
    Task<TeacherSeekRequest?> FindRequestAsync(TenantId tenantId, TeacherSeekRequestId id, CancellationToken cancellationToken);

    // Tracked, by id alone: a teacher answers a request without belonging to its space, so the scope is the request itself.
    Task<TeacherSeekRequest?> FindRequestForAnswerAsync(TeacherSeekRequestId id, CancellationToken cancellationToken);

    // The Open request of this space and discipline, tracked — the application half of «at most one active per discipline»; the
    // partial unique index is the other half. A request past its expiry that the sweep has not reached yet still counts as open here.
    Task<TeacherSeekRequest?> FindOpenAsync(TenantId tenantId, string discipline, CancellationToken cancellationToken);

    // The space's own Open requests that still answer (not yet past their expiry), newest first, read-only. One per discipline at most.
    Task<IReadOnlyList<TeacherSeekRequest>> GetOpenOfSpaceAsync(TenantId tenantId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<TeacherSeekResponse?> FindResponseAsync(TeacherSeekRequestId requestId, PlatformActorId teacher, CancellationToken cancellationToken);

    // The teachers who answered «Відгукнутися» to one request of this space, oldest answer first, read-only; a dismissed row is not one.
    Task<IReadOnlyList<PlatformActorId>> GetRespondersAsync(TenantId tenantId, TeacherSeekRequestId requestId, CancellationToken cancellationToken);

    // The requests of this space the teacher answered «Відгукнутися» to, read-only — the write basis of D52-X63d (1) asks whether one of them still keeps it.
    Task<IReadOnlyList<TeacherSeekRequest>> GetRespondedRequestsAsync(TenantId tenantId, PlatformActorId teacher, CancellationToken cancellationToken);

    Task AddAsync(TeacherSeekRequest request, CancellationToken cancellationToken);

    Task AddAsync(TeacherSeekResponse response, CancellationToken cancellationToken);

    // The expiry sweep: Open requests whose expiry has passed, oldest first, bounded. Tracked — the sweep mutates them.
    // The teacher-side sweep (#12156 layer 4): every request still answerable at `now`, across spaces, oldest first. Not tracked.
    Task<IReadOnlyList<TeacherSeekRequest>> GetOpenAtAsync(DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlyList<TeacherSeekRequest>> GetOpenDueAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken);

    // Commits ONE request's transition and answers false when another writer resolved the same row first (its xmin no longer matches).
    Task<bool> TrySaveConcurrentlyAsync(TeacherSeekRequest request, CancellationToken cancellationToken);

    // Raises relationships.teacher_seek_already_open / _already_answered when the unique index refuses the write (a lost race).
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

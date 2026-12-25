// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// DEC-255 D21-S3. The studio's side is tenant-scoped; the asked teacher's list crosses tenants by construction (she may be asked by several studios).
public interface ISubstitutionRequestRepository
{
    Task<SubstitutionRequest?> FindAsync(TenantId studioTenant, SubstitutionRequestId id, CancellationToken cancellationToken);

    // The one live request about a class, if there is one — what makes asking twice impossible while an answer is awaited.
    Task<SubstitutionRequest?> FindPendingForSlotAsync(TenantId studioTenant, ScheduleSlotId slotId, CancellationToken cancellationToken);

    // The Pending requests about a whole series: one is anchored on one class, so a later cancelled class of the series is found only by the group.
    Task<IReadOnlyList<SubstitutionRequest>> ListPendingForSeriesAsync(TenantId studioTenant, Guid recurrenceGroupId, CancellationToken cancellationToken);

    // The asked teacher's own list. The one read with no tenant predicate: its callers are the teacher's OWN screen only, and the actor comes from the session.
    Task<IReadOnlyList<SubstitutionRequest>> ListForAskedActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    // The newest request of each of these classes (a class with none is absent) — what says a class is still looking for a replacement: the newest is awaited, or was declined or lapsed.
    Task<IReadOnlyList<SubstitutionRequest>> GetLatestForSlotsAsync(TenantId studioTenant, IReadOnlyList<ScheduleSlotId> slotIds, CancellationToken cancellationToken);

    // The sweeper's batch: Pending requests past their deadline, oldest first, bounded. Cross-tenant by design.
    Task<IReadOnlyList<SubstitutionRequest>> GetDuePendingAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken);

    Task AddAsync(SubstitutionRequest request, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

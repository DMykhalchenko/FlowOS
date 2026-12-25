// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Scheduling.Application;

internal sealed class FakeSubstitutionRequestRepository : ISubstitutionRequestRepository
{
    private readonly List<SubstitutionRequest> _store = [];

    public IReadOnlyList<SubstitutionRequest> Store => _store;

    public Task<SubstitutionRequest?> FindAsync(TenantId studioTenant, SubstitutionRequestId id, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(r => r.Id == id && r.TenantId == studioTenant));

    public Task<SubstitutionRequest?> FindPendingForSlotAsync(TenantId studioTenant, ScheduleSlotId slotId, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(r => r.TenantId == studioTenant && r.SlotId == slotId && r.Status == SubstitutionStatus.Pending));

    public Task<IReadOnlyList<SubstitutionRequest>> ListPendingForSeriesAsync(TenantId studioTenant, Guid recurrenceGroupId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<SubstitutionRequest>>(
            [.. _store.Where(r => r.TenantId == studioTenant && r.RecurrenceGroupId == recurrenceGroupId && r.Status == SubstitutionStatus.Pending).OrderBy(r => r.RequestedAt)]);

    public Task<IReadOnlyList<SubstitutionRequest>> ListForAskedActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<SubstitutionRequest>>([.. _store.Where(r => r.RequestedActorId == actorId).OrderByDescending(r => r.RequestedAt)]);

    public Task<IReadOnlyList<SubstitutionRequest>> GetLatestForSlotsAsync(TenantId studioTenant, IReadOnlyList<ScheduleSlotId> slotIds, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<SubstitutionRequest>>(
            [.. _store.Where(r => r.TenantId == studioTenant && slotIds.Contains(r.SlotId)).GroupBy(r => r.SlotId).Select(g => g.OrderByDescending(r => r.RequestedAt).First())]);

    public Task<IReadOnlyList<SubstitutionRequest>> GetDuePendingAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<SubstitutionRequest>>(
            [.. _store.Where(r => r.Status == SubstitutionStatus.Pending && r.ResponseDeadlineUtc <= now).OrderBy(r => r.ResponseDeadlineUtc).Take(batchSize)]);

    public Task AddAsync(SubstitutionRequest request, CancellationToken cancellationToken)
    {
        _store.Add(request);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class SubstitutionRequestRepository : ISubstitutionRequestRepository
{
    private readonly SchedulingDbContext _db;

    public SubstitutionRequestRepository(SchedulingDbContext db) => _db = db;

    public Task<SubstitutionRequest?> FindAsync(TenantId studioTenant, SubstitutionRequestId id, CancellationToken cancellationToken)
        => _db.SubstitutionRequests.FirstOrDefaultAsync(r => r.Id == id && r.TenantId == studioTenant, cancellationToken);

    public Task<SubstitutionRequest?> FindPendingForSlotAsync(TenantId studioTenant, ScheduleSlotId slotId, CancellationToken cancellationToken)
        => _db.SubstitutionRequests.FirstOrDefaultAsync(
            r => r.TenantId == studioTenant && r.SlotId == slotId && r.Status == SubstitutionStatus.Pending, cancellationToken);

    public async Task<IReadOnlyList<SubstitutionRequest>> ListPendingForSeriesAsync(TenantId studioTenant, Guid recurrenceGroupId, CancellationToken cancellationToken)
        => await _db.SubstitutionRequests
            .Where(r => r.TenantId == studioTenant && r.RecurrenceGroupId == recurrenceGroupId && r.Status == SubstitutionStatus.Pending)
            .OrderBy(r => r.RequestedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    // Matches on the actor alone: the list crosses tenants on purpose.
    public async Task<IReadOnlyList<SubstitutionRequest>> ListForAskedActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.SubstitutionRequests
            .Where(r => r.RequestedActorId == actorId)
            .OrderByDescending(r => r.RequestedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<SubstitutionRequest>> GetLatestForSlotsAsync(TenantId studioTenant, IReadOnlyList<ScheduleSlotId> slotIds, CancellationToken cancellationToken)
    {
        if (slotIds.Count == 0)
            return [];

        var requests = await _db.SubstitutionRequests
            .Where(r => r.TenantId == studioTenant && slotIds.Contains(r.SlotId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return [.. requests.GroupBy(r => r.SlotId).Select(g => g.OrderByDescending(r => r.RequestedAt).First())];
    }

    public async Task<IReadOnlyList<SubstitutionRequest>> GetDuePendingAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
        => await _db.SubstitutionRequests
            .Where(r => r.Status == SubstitutionStatus.Pending && r.ResponseDeadlineUtc <= now)
            .OrderBy(r => r.ResponseDeadlineUtc)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task AddAsync(SubstitutionRequest request, CancellationToken cancellationToken)
    {
        _db.SubstitutionRequests.Add(request);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}

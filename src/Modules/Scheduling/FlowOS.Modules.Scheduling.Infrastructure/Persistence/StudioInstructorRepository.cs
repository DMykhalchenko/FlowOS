// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class StudioInstructorRepository : IStudioInstructorRepository
{
    private readonly SchedulingDbContext _db;

    public StudioInstructorRepository(SchedulingDbContext db) => _db = db;

    public Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.StudioInstructors
              .FirstOrDefaultAsync(i => i.Id == id && i.TenantId == tenantId, cancellationToken);

    public async Task<IReadOnlyList<StudioInstructor>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => await _db.StudioInstructors
                    .Where(i => i.TenantId == tenantId && !i.IsArchived)
                    .OrderBy(i => i.DisplayName)
                    .ThenBy(i => i.Id) // #11449
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

    public async Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(
        IReadOnlyList<PlatformActorId> actorIds, CancellationToken cancellationToken)
    {
        if (actorIds.Count == 0) return [];
        var rawIds = actorIds.Select(a => a.Value).ToHashSet();
        // Two-step: push the null filter to SQL; the Contains on nullable-struct.Value.Value
        // cannot be translated by EF Core and must be evaluated in memory.
        var candidates = await _db.StudioInstructors
            .Where(i => i.LinkedActorId != null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return candidates.Where(i => rawIds.Contains(i.LinkedActorId!.Value.Value)).ToList();
    }

    public async Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(
        IReadOnlyList<StudioInstructorId> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0) return [];
        var rawIds = ids.Select(i => i.Value).ToHashSet();
        var candidates = await _db.StudioInstructors.ToListAsync(cancellationToken).ConfigureAwait(false);
        return candidates.Where(i => rawIds.Contains(i.Id.Value)).ToList();
    }

    public Task AddAsync(StudioInstructor instructor, CancellationToken cancellationToken)
    {
        _db.StudioInstructors.Add(instructor);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(StudioInstructor instructor, CancellationToken cancellationToken)
    {
        _db.StudioInstructors.Remove(instructor);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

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

    public async Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(
        IReadOnlyList<PlatformActorId> actorIds, CancellationToken cancellationToken)
    {
        if (actorIds.Count == 0) return [];
        var rawIds = actorIds.Select(a => a.Value).ToList();
        return await _db.StudioInstructors
            .Where(i => i.LinkedActorId != null && rawIds.Contains(i.LinkedActorId!.Value.Value))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task AddAsync(StudioInstructor instructor, CancellationToken cancellationToken)
    {
        _db.StudioInstructors.Add(instructor);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

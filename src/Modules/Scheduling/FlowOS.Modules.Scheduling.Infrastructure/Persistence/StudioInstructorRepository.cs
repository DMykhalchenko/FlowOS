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

    public Task AddAsync(StudioInstructor instructor, CancellationToken cancellationToken)
    {
        _db.StudioInstructors.Add(instructor);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class EfStudioCollaborationRepository : IStudioCollaborationRepository
{
    private readonly PractitionerDbContext _db;

    public EfStudioCollaborationRepository(PractitionerDbContext db) => _db = db;

    public Task<StudioCollaboration?> FindAsync(CollaborationId id, CancellationToken cancellationToken)
        => _db.StudioCollaborations.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<StudioCollaboration>> GetByTenantAsync(
        TenantId tenantId, int skip, int take, CancellationToken cancellationToken)
        => await _db.StudioCollaborations
            .Where(c => c.TenantId == tenantId)
            .OrderBy(c => c.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<StudioCollaboration>> GetByActorAsync(
        PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.StudioCollaborations
            .Where(c => c.PractitionerActorId == actorId)
            .ToListAsync(cancellationToken);

    public Task AddAsync(StudioCollaboration collaboration, CancellationToken cancellationToken)
    {
        _db.StudioCollaborations.Add(collaboration);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

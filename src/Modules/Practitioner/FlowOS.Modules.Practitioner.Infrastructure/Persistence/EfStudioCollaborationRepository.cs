// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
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

    public Task<bool> HasActiveAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
        => _db.StudioCollaborations.AnyAsync(
            c => c.TenantId == tenantId && c.PractitionerActorId == actorId && c.Status == CollaborationStatus.Active, cancellationToken);

    public async Task<IReadOnlyList<StudioCollaboration>> GetLiveByTenantAsync(
        TenantId tenantId, CancellationToken cancellationToken)
        => await _db.StudioCollaborations
            .Where(c => c.TenantId == tenantId
                && (c.Status == CollaborationStatus.Active || c.Status == CollaborationStatus.Paused))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<StudioCollaboration>> GetPendingRequestsByTenantAsync(
        TenantId tenantId, CancellationToken cancellationToken)
        => await _db.StudioCollaborations
            .Where(c => c.TenantId == tenantId
                && c.Status == CollaborationStatus.Invited
                && c.InitiatedBy == CollaborationPartyRole.Practitioner)
            .ToListAsync(cancellationToken);

    // TenantId, Status and ProfileId are plain scalar columns (no JSONB/owned-type translation
    // limitation, unlike PractitionerProfile.Disciplines) — this translates to SQL directly.
    public async Task<IReadOnlyList<PractitionerProfileId>> GetActiveProfileIdsByTenantsAsync(
        IReadOnlyList<TenantId> tenantIds, CancellationToken cancellationToken)
    {
        if (tenantIds.Count == 0) return [];

        return await _db.StudioCollaborations
            .Where(c => tenantIds.Contains(c.TenantId) && c.Status == CollaborationStatus.Active)
            .Select(c => c.ProfileId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public Task AddAsync(StudioCollaboration collaboration, CancellationToken cancellationToken)
    {
        _db.StudioCollaborations.Add(collaboration);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

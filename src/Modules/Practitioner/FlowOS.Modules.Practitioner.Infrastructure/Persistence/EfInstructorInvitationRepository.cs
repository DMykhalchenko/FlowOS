// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Invitations;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class EfInstructorInvitationRepository : IInstructorInvitationRepository
{
    private readonly PractitionerDbContext _db;

    public EfInstructorInvitationRepository(PractitionerDbContext db) => _db = db;

    public Task<InstructorInvitation?> FindAsync(InstructorInvitationId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.InstructorInvitations.FirstOrDefaultAsync(i => i.Id == id && i.TenantId == tenantId, cancellationToken);

    public Task<InstructorInvitation?> FindByTokenAsync(InstructorInvitationToken token, CancellationToken cancellationToken)
        => _db.InstructorInvitations.FirstOrDefaultAsync(i => i.Token == token, cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetPendingTargetsAsync(TenantId tenantId, DateTimeOffset nowUtc, CancellationToken cancellationToken)
        => await _db.InstructorInvitations
            .Where(i => i.TenantId == tenantId && i.Status == InstructorInvitationStatus.Pending && i.ExpiresAt > nowUtc)
            .Select(i => i.TargetStudioInstructorId)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<InstructorInvitation?> FindOpenByTargetAsync(
        TenantId tenantId, Guid targetStudioInstructorId, CancellationToken cancellationToken)
        => _db.InstructorInvitations
            .Where(i => i.TenantId == tenantId
                && i.TargetStudioInstructorId == targetStudioInstructorId
                && i.Status != InstructorInvitationStatus.Accepted)
            .OrderByDescending(i => i.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public Task AddAsync(InstructorInvitation invitation, CancellationToken cancellationToken)
    {
        _db.InstructorInvitations.Add(invitation);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

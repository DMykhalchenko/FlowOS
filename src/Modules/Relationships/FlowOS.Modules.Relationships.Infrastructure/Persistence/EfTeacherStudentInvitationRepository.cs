// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.Persistence;

public sealed class EfTeacherStudentInvitationRepository : ITeacherStudentInvitationRepository
{
    private readonly RelationshipsDbContext _db;

    public EfTeacherStudentInvitationRepository(RelationshipsDbContext db) => _db = db;

    public Task<TeacherStudentInvitation?> FindByTokenAsync(TeacherInvitationToken token, CancellationToken cancellationToken)
        => _db.TeacherStudentInvitations.FirstOrDefaultAsync(i => i.Token == token, cancellationToken);

    public Task<TeacherStudentInvitation?> FindForTeacherAsync(
        PlatformActorId teacherId, TeacherStudentInvitationId id, CancellationToken cancellationToken)
        => _db.TeacherStudentInvitations.FirstOrDefaultAsync(i => i.Id == id && i.TeacherId == teacherId, cancellationToken);

    public Task<TeacherStudentInvitation?> FindPendingForContactAsync(
        PlatformActorId teacherId, string normalizedContact, CancellationToken cancellationToken)
        => _db.TeacherStudentInvitations.FirstOrDefaultAsync(
            i => i.TeacherId == teacherId
                 && i.Status == TeacherStudentInvitationStatus.Pending
                 && i.Contact == normalizedContact,
            cancellationToken);

    public async Task<IReadOnlyList<TeacherStudentInvitation>> GetPendingForTeacherAsync(
        PlatformActorId teacherId, DateTimeOffset now, CancellationToken cancellationToken)
        => await _db.TeacherStudentInvitations.AsNoTracking()
            .Where(i => i.TeacherId == teacherId && i.Status == TeacherStudentInvitationStatus.Pending && i.ExpiresAt > now)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<TeacherStudentInvitation>> GetLapsedHoldingPersonalDataAsync(
        DateTimeOffset cutoff, int batchSize, CancellationToken cancellationToken)
        => await _db.TeacherStudentInvitations
            .Where(i => i.Status == TeacherStudentInvitationStatus.Pending
                        && i.ExpiresAt <= cutoff
                        && (i.InviteeName != null || i.Contact != null))
            .OrderBy(i => i.ExpiresAt)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task AddAsync(TeacherStudentInvitation invitation, CancellationToken cancellationToken)
    {
        _db.TeacherStudentInvitations.Add(invitation);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}

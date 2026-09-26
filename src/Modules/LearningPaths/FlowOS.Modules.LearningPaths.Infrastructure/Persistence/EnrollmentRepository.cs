// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.LearningPaths.Infrastructure.Persistence;

public sealed class EnrollmentRepository : IEnrollmentRepository
{
    private readonly LearningPathsDbContext _db;
    public EnrollmentRepository(LearningPathsDbContext db) => _db = db;

    public Task<Enrollment?> FindAsync(EnrollmentId id, PlanOwner owner, CancellationToken cancellationToken)
        => _db.Enrollments
             .Include(e => e.Progress)
             .FirstOrDefaultAsync(
                 e => e.Id == id && e.PlanOwnerKind == owner.Kind && e.PlanOwnerId == owner.Id,
                 cancellationToken);

    public Task<Enrollment?> FindActiveAsync(
        LearningPathId learningPathId, EnrollmentSubject subject, CancellationToken cancellationToken)
        => _db.Enrollments
             .Include(e => e.Progress)
             .FirstOrDefaultAsync(
                 e => e.LearningPathId == learningPathId
                   && e.SubjectKind == subject.Kind
                   && e.SubjectId == subject.Id
                   && e.Status == EnrollmentStatus.Active,
                 cancellationToken);

    public async Task<IReadOnlyList<Enrollment>> GetBySubjectAsync(
        PlanOwner owner, EnrollmentSubject subject, CancellationToken cancellationToken)
    {
        var results = await _db.Enrollments
            .Include(e => e.Progress)
            .Where(e => e.PlanOwnerKind == owner.Kind && e.PlanOwnerId == owner.Id
                     && e.SubjectKind == subject.Kind && e.SubjectId == subject.Id)
            .OrderByDescending(e => e.EnrolledAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return results;
    }

    public async Task<IReadOnlyList<Enrollment>> GetByClientsAcrossTenantsAsync(
        IReadOnlyCollection<Guid> clientIds, CancellationToken cancellationToken)
    {
        if (clientIds.Count == 0) return [];

        var results = await _db.Enrollments
            .Include(e => e.Progress)
            .Where(e => e.SubjectKind == EnrollmentSubjectKind.Client && clientIds.Contains(e.SubjectId))
            .OrderByDescending(e => e.EnrolledAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return results;
    }

    public async Task<IReadOnlyList<Enrollment>> GetByLearningPathAsync(
        PlanOwner owner, LearningPathId learningPathId, CancellationToken cancellationToken)
    {
        var results = await _db.Enrollments
            .Include(e => e.Progress)
            .Where(e => e.PlanOwnerKind == owner.Kind && e.PlanOwnerId == owner.Id && e.LearningPathId == learningPathId)
            .OrderByDescending(e => e.EnrolledAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return results;
    }

    public async Task<IReadOnlyList<Enrollment>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.Enrollments
             .Include(e => e.Progress)
             .Where(e => (e.PlanOwnerKind == PlanOwnerKind.Practitioner && e.PlanOwnerId == actorId.Value)
                      || (e.SubjectKind == EnrollmentSubjectKind.PlatformActor && e.SubjectId == actorId.Value))
             .ToListAsync(cancellationToken)
             .ConfigureAwait(false);

    public Task AddAsync(Enrollment enrollment, CancellationToken cancellationToken)
    {
        _db.Enrollments.Add(enrollment);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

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

    // #13886 — one query with joins for the progress and the hours, as EF already did when nobody said (it warned about that).
    private IQueryable<Enrollment> Aggregates => _db.Enrollments.AsSingleQuery();

    public Task<Enrollment?> FindAsync(EnrollmentId id, PlanOwner owner, CancellationToken cancellationToken)
        => Aggregates
             .Include(e => e.Progress)
             .FirstOrDefaultAsync(
                 e => e.Id == id && e.PlanOwnerKind == owner.Kind && e.PlanOwnerId == owner.Id,
                 cancellationToken);

    public Task<Enrollment?> FindActiveAsync(
        LearningPathId learningPathId, EnrollmentSubject subject, CancellationToken cancellationToken)
        => Aggregates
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
        var results = await Aggregates
            .Include(e => e.Progress)
            .Where(e => e.PlanOwnerKind == owner.Kind && e.PlanOwnerId == owner.Id
                     && e.SubjectKind == subject.Kind && e.SubjectId == subject.Id)
            .OrderByDescending(e => e.EnrolledAt)
            .ThenBy(e => e.Id) // #11449 — an enrolment of one instant keeps one place
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return results;
    }

    public async Task<IReadOnlyList<Enrollment>> GetForSubjectsAsync(
        IReadOnlyCollection<EnrollmentSubject> subjects, CancellationToken cancellationToken)
    {
        if (subjects.Count == 0) return [];

        // Split by kind rather than translating a list-of-tuples .Contains: each half is the exact shape
        // the retired GetByClientsAcrossTenantsAsync already proved translates cleanly, and DEC-146 (item 5 is DEC-154's) only
        // ever has two kinds to split over.
        var clientIds = subjects.Where(s => s.Kind == EnrollmentSubjectKind.Client).Select(s => s.Id).ToList();
        var actorIds = subjects.Where(s => s.Kind == EnrollmentSubjectKind.PlatformActor).Select(s => s.Id).ToList();

        var results = await Aggregates
            .Include(e => e.Progress)
            .Where(e =>
                (e.SubjectKind == EnrollmentSubjectKind.Client && clientIds.Contains(e.SubjectId))
                || (e.SubjectKind == EnrollmentSubjectKind.PlatformActor && actorIds.Contains(e.SubjectId)))
            .OrderByDescending(e => e.EnrolledAt)
            .ThenBy(e => e.Id) // #11449 — an enrolment of one instant keeps one place
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return results;
    }

    public async Task<IReadOnlyDictionary<LearningPathId, int>> CountStudentsByPlanAsync(PlanOwner owner, CancellationToken cancellationToken)
    {
        var rows = await Aggregates
            .Where(e => e.PlanOwnerKind == owner.Kind && e.PlanOwnerId == owner.Id && e.Status != EnrollmentStatus.Withdrawn)
            .GroupBy(e => e.LearningPathId)
            .Select(g => new { PathId = g.Key, Count = g.Count() })
            // order-free: folded into a dictionary keyed by plan, never read as a list
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.PathId, r => r.Count);
    }

    public async Task<IReadOnlyList<Enrollment>> GetByLearningPathAsync(
        PlanOwner owner, LearningPathId learningPathId, CancellationToken cancellationToken)
    {
        var results = await Aggregates
            .Include(e => e.Progress)
            .Where(e => e.PlanOwnerKind == owner.Kind && e.PlanOwnerId == owner.Id && e.LearningPathId == learningPathId)
            .OrderByDescending(e => e.EnrolledAt)
            .ThenBy(e => e.Id) // #11449 — an enrolment of one instant keeps one place
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return results;
    }

    public async Task<IReadOnlyList<Enrollment>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await Aggregates
             .Include(e => e.Progress)
             .Where(e => (e.PlanOwnerKind == PlanOwnerKind.Practitioner && e.PlanOwnerId == actorId.Value)
                      || (e.SubjectKind == EnrollmentSubjectKind.PlatformActor && e.SubjectId == actorId.Value))
             .OrderByDescending(e => e.EnrolledAt)
             .ThenBy(e => e.Id) // #11449 — the same order as the three reads above
             .ToListAsync(cancellationToken)
             .ConfigureAwait(false);

    public Task AddAsync(Enrollment enrollment, CancellationToken cancellationToken)
    {
        _db.Enrollments.Add(enrollment);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => LearningPathsSave.SaveAsync(_db, cancellationToken);
}

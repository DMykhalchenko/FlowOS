// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.LearningPaths.Infrastructure.Persistence;

public sealed class EnrollmentRepository : IEnrollmentRepository
{
    private readonly LearningPathsDbContext _db;
    public EnrollmentRepository(LearningPathsDbContext db) => _db = db;

    public Task<Enrollment?> FindAsync(EnrollmentId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.Enrollments
             .Include(e => e.Progress)
             .FirstOrDefaultAsync(e => e.Id == id && e.TenantId == tenantId, cancellationToken);

    public Task<Enrollment?> FindActiveAsync(
        TenantId tenantId, LearningPathId learningPathId, Guid clientId, CancellationToken cancellationToken)
        => _db.Enrollments
             .Include(e => e.Progress)
             .FirstOrDefaultAsync(
                 e => e.TenantId == tenantId
                   && e.LearningPathId == learningPathId
                   && e.ClientId == clientId
                   && e.Status == EnrollmentStatus.Active,
                 cancellationToken);

    public async Task<IReadOnlyList<Enrollment>> GetByClientAsync(
        TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        var results = await _db.Enrollments
            .Include(e => e.Progress)
            .Where(e => e.TenantId == tenantId && e.ClientId == clientId)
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
            .Where(e => clientIds.Contains(e.ClientId))
            .OrderByDescending(e => e.EnrolledAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return results;
    }

    public async Task<IReadOnlyList<Enrollment>> GetByLearningPathAsync(
        TenantId tenantId, LearningPathId learningPathId, CancellationToken cancellationToken)
    {
        var results = await _db.Enrollments
            .Include(e => e.Progress)
            .Where(e => e.TenantId == tenantId && e.LearningPathId == learningPathId)
            .OrderByDescending(e => e.EnrolledAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return results;
    }

    public Task AddAsync(Enrollment enrollment, CancellationToken cancellationToken)
    {
        _db.Enrollments.Add(enrollment);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

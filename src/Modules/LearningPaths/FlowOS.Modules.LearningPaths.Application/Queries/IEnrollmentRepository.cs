// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

public interface IEnrollmentRepository
{
    Task<Enrollment?> FindAsync(EnrollmentId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<Enrollment?> FindActiveAsync(TenantId tenantId, LearningPathId learningPathId, Guid clientId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Enrollment>> GetByClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);

    // The studio's own read: everyone enrolled in ONE path, any status — LearningPathDetail's progress
    // section (component-canon §6b's read-only region). Distinct from GetByClientAsync, which is the
    // opposite axis (one client, every path they hold).
    Task<IReadOnlyList<Enrollment>> GetByLearningPathAsync(TenantId tenantId, LearningPathId learningPathId, CancellationToken cancellationToken);
    Task AddAsync(Enrollment enrollment, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

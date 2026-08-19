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
    Task AddAsync(Enrollment enrollment, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

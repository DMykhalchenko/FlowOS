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

    // Cross-tenant on purpose (#5246), the same shape as CRM's GetByLinkedActorAcrossTenantsAsync and
    // Memberships' GetByClientsAcrossTenantsAsync: a student's own «Навчання» cell spans every studio
    // they hold a client relationship with, and ClientIds is a SET because a CRM ClientId is minted per
    // tenant — one id answers for one studio. No TenantId filter, deliberately.
    Task<IReadOnlyList<Enrollment>> GetByClientsAcrossTenantsAsync(IReadOnlyCollection<Guid> clientIds, CancellationToken cancellationToken);

    // The studio's own read: everyone enrolled in ONE path, any status — LearningPathDetail's progress
    // section (component-canon §6b's read-only region). Distinct from GetByClientAsync, which is the
    // opposite axis (one client, every path they hold).
    Task<IReadOnlyList<Enrollment>> GetByLearningPathAsync(TenantId tenantId, LearningPathId learningPathId, CancellationToken cancellationToken);
    Task AddAsync(Enrollment enrollment, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

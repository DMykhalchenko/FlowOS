// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public interface IMembershipPlanRepository
{
    Task<MembershipPlan?> FindAsync(MembershipPlanId id, TenantId tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// The plans a tenant is currently offering — the storefront's list (#3740). Active only: an inactive
    /// plan is one the studio has withdrawn from sale, and showing it would offer something that cannot be
    /// bought.
    /// </summary>
    Task<IReadOnlyList<MembershipPlan>> GetActiveAsync(TenantId tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// Every plan of the tenant, active or not — the admin catalog (#3731), where a withdrawn plan must
    /// stay visible so it can be re-activated or edited.
    /// </summary>
    Task<IReadOnlyList<MembershipPlan>> GetAllAsync(TenantId tenantId, CancellationToken cancellationToken);

    Task AddAsync(MembershipPlan plan, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

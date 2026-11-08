// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public interface IMembershipExtensionPaymentRepository
{
    Task<MembershipExtensionPayment?> FindAsync(MembershipExtensionId id, TenantId tenantId, CancellationToken cancellationToken);

    Task AddAsync(MembershipExtensionPayment payment, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

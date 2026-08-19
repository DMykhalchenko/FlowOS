// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Queries;

public interface ITenantPaymentPolicyRepository
{
    Task<TenantPaymentPolicy?> FindByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task AddAsync(TenantPaymentPolicy policy, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

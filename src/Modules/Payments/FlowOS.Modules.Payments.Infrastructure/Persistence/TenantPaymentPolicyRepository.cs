// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class TenantPaymentPolicyRepository : ITenantPaymentPolicyRepository
{
    private readonly PaymentsDbContext _db;

    public TenantPaymentPolicyRepository(PaymentsDbContext db) => _db = db;

    public Task<TenantPaymentPolicy?> FindByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.TenantPaymentPolicies.FirstOrDefaultAsync(p => p.TenantId == tenantId, cancellationToken);

    public Task AddAsync(TenantPaymentPolicy policy, CancellationToken cancellationToken)
    {
        _db.TenantPaymentPolicies.Add(policy);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

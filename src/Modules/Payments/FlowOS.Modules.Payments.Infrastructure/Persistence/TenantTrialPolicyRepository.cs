// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class TenantTrialPolicyRepository : ITenantTrialPolicyRepository
{
    private readonly PaymentsDbContext _db;

    public TenantTrialPolicyRepository(PaymentsDbContext db) => _db = db;

    public Task<TenantTrialPolicy?> FindByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.TenantTrialPolicies.FirstOrDefaultAsync(p => p.TenantId == tenantId, cancellationToken);

    public Task AddAsync(TenantTrialPolicy policy, CancellationToken cancellationToken)
    {
        _db.TenantTrialPolicies.Add(policy);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

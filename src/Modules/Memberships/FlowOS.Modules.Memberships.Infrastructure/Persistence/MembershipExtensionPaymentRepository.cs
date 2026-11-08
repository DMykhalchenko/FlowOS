// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence;

public sealed class MembershipExtensionPaymentRepository : IMembershipExtensionPaymentRepository
{
    private readonly MembershipsDbContext _db;
    public MembershipExtensionPaymentRepository(MembershipsDbContext db) => _db = db;

    public Task<MembershipExtensionPayment?> FindAsync(MembershipExtensionId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.MembershipExtensionPayments.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId, cancellationToken);

    public Task AddAsync(MembershipExtensionPayment payment, CancellationToken cancellationToken)
    {
        _db.MembershipExtensionPayments.Add(payment);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}

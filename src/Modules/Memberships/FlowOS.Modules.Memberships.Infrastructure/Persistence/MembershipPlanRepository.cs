// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence;

public sealed class MembershipPlanRepository : IMembershipPlanRepository
{
    private readonly MembershipsDbContext _db;
    public MembershipPlanRepository(MembershipsDbContext db) => _db = db;

    public Task<MembershipPlan?> FindAsync(MembershipPlanId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.MembershipPlans.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId, cancellationToken);

    // Both list queries are AsNoTracking with a tiebreaker on Id:
    //
    // · AsNoTracking — they feed a pure DTO projection, and in Blazor Server one DI scope is the whole
    //   circuit (ADR-0014), so tracked rows would sit in the ChangeTracker for the circuit's life and any
    //   later SaveChangesAsync on that scope could flush an accidental mutation of one.
    // · ThenBy(Id) — price alone is not a total order. Two plans at the same price have no defined relative
    //   order in Postgres, so the list could come back differently on successive renders. MembershipRepository
    //   orders by Id for the same reason.
    public async Task<IReadOnlyList<MembershipPlan>> GetActiveAsync(TenantId tenantId, CancellationToken cancellationToken)
        => await _db.MembershipPlans
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.IsActive)
            .OrderBy(p => p.PriceKopecks).ThenBy(p => p.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<MembershipPlan>> GetAllAsync(TenantId tenantId, CancellationToken cancellationToken)
        => await _db.MembershipPlans
            .AsNoTracking()
            .Where(p => p.TenantId == tenantId)
            .OrderBy(p => p.PriceKopecks).ThenBy(p => p.Id)
            .ToListAsync(cancellationToken);

    public Task AddAsync(MembershipPlan plan, CancellationToken cancellationToken)
    {
        _db.MembershipPlans.Add(plan);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence;

public sealed class MembershipRepository : IMembershipRepository
{
    private readonly MembershipsDbContext _db;
    public MembershipRepository(MembershipsDbContext db) => _db = db;

    public Task<Membership?> FindAsync(MembershipId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.Memberships.FirstOrDefaultAsync(m => m.Id == id && m.TenantId == tenantId, cancellationToken);

    public Task<IReadOnlyList<Membership>> GetByClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken cancellationToken)
        => _db.Memberships
              .Where(m => m.TenantId == tenantId && m.ClientId == clientId)
              .ToListAsync(cancellationToken)
              .ContinueWith(t => (IReadOnlyList<Membership>)t.Result, TaskScheduler.Default);

    public Task AddAsync(Membership membership, CancellationToken cancellationToken)
    {
        _db.Memberships.Add(membership);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}

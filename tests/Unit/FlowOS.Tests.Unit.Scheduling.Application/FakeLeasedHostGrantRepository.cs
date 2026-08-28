using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #4626 — the projection of Leasing's live grants. Empty by default, which is the state every existing
// slot-creation test is written against: no grant, so the slot is the studio's.
internal sealed class FakeLeasedHostGrantRepository : ILeasedHostGrantRepository
{
    private readonly List<LeasedHostGrant> _grants = [];

    public Task<IReadOnlyList<LeasedHostGrant>> ListForActorAsync(
        TenantId tenantId, PlatformActorId granteeActorId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<LeasedHostGrant>>(
            _grants.Where(g => g.TenantId == tenantId && g.GranteeActorId == granteeActorId).ToList());

    public Task<LeasedHostGrant?> FindAsync(Guid hostLeaseId, CancellationToken cancellationToken)
        => Task.FromResult(_grants.FirstOrDefault(g => g.HostLeaseId == hostLeaseId));

    public void Add(LeasedHostGrant grant) => _grants.Add(grant);

    public void Remove(LeasedHostGrant grant) => _grants.Remove(grant);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

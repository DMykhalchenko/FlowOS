using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #4626 — the projection of Leasing's live grants. Empty by default, which is the state every existing
// slot-creation test is written against: no grant, so the slot is the studio's.
internal sealed class FakeLeasedHostGrantRepository : ILeasedHostGrantRepository
{
    private readonly List<LeasedHostGrant> _grants = [];

    // #4653 — the fake applies the SAME window predicate the SQL one does, deliberately. A fake that
    // ignored `asOfUtc` and returned everything would leave every test here green whatever the real query
    // filtered, which is the shape that blinds a whole suite.
    public Task<IReadOnlyList<LeasedHostGrant>> ListForActorAsync(
        TenantId tenantId, PlatformActorId granteeActorId, DateTimeOffset asOfUtc, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<LeasedHostGrant>>(
            _grants.Where(g => g.TenantId == tenantId
                            && g.GranteeActorId == granteeActorId
                            && g.EndedAtUtc is null
                            && g.EffectiveFromUtc <= asOfUtc
                            && asOfUtc < g.EffectiveToUtc).ToList());

    public Task<IReadOnlyList<LeasedHostGrant>> ListForHallAsync(
        TenantId tenantId, HallId hallId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<LeasedHostGrant>>(
            _grants.Where(g => g.TenantId == tenantId
                            && g.HallId == hallId
                            && g.EndedAtUtc is null
                            && g.EffectiveFromUtc < toUtc
                            && fromUtc < g.EffectiveToUtc).ToList());

    public Task<LeasedHostGrant?> FindAsync(Guid hostLeaseId, CancellationToken cancellationToken)
        => Task.FromResult(_grants.FirstOrDefault(g => g.HostLeaseId == hostLeaseId));

    // The tests' own way to arrange a projected grant (not part of the interface).
    public void Add(LeasedHostGrant grant) => _grants.Add(grant);

    // #7756 — false when a row under the same lease exists, like the real repository's unique key.
    public Task<bool> TryAddAsync(LeasedHostGrant grant, CancellationToken cancellationToken)
    {
        if (_grants.Any(g => g.HostLeaseId == grant.HostLeaseId))
            return Task.FromResult(false);

        _grants.Add(grant);
        return Task.FromResult(true);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Adapters;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;

namespace FlowOS.Tests.Component;

/// <summary>
/// #8656 / AUD-MEMB-005 — the visit is drawn against the day the CLASS was held, not the day the occurrence
/// happened to seal. The timeout sweep seals a class 25 hours after it ends, so a class held on a membership's
/// last valid day is always sealed on a later day; drawing on the seal day threw membership.expired and the
/// attended class was never charged.
/// </summary>
public sealed class MembershipConsumeAdapterTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset LastValidDay = new(2026, 10, 20, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassEndedAt = new(2026, 10, 20, 18, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset SealedAt = new(2026, 10, 22, 7, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class SingleMembershipRepository(Membership membership) : IMembershipRepository
    {
        public Task<Membership?> FindByDrawnAttendanceAsync(TenantId tenantId, Guid attendanceId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> GetDrawnAttendanceIdsAsync(TenantId tenantId, IReadOnlyCollection<Guid> attendanceIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Membership?> FindAsync(MembershipId id, TenantId tenantId, CancellationToken ct)
            => Task.FromResult<Membership?>(membership.Id == id ? membership : null);

        public Task<IReadOnlyList<Membership>> GetSharedAcrossTenantsAsync(IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Membership>>([]);
        public void TouchForConcurrency(Membership membership) { }
        public Task<IReadOnlyList<Membership>> GetSharedWithClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<Membership>> GetByClientAsync(TenantId tenantId, MembershipClientId clientId, int skip, int take, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<Membership>> GetExpiringInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<Membership>> GetByClientsAsync(TenantId tenantId, IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<Membership>> GetExpiringCandidatesAsync(TenantId tenantId, DateTimeOffset notBefore, DateTimeOffset endsOnOrBefore, int maxRemainingVisits, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, int>> CountActiveBySourcePlanAsync(TenantId tenantId, DateTimeOffset notBefore, CancellationToken ct) => Task.FromResult<IReadOnlyDictionary<Guid, int>>(new Dictionary<Guid, int>());
        public Task<int> CountByClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<Membership>> GetByClientsAcrossTenantsAsync(IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken ct)
            => throw new NotSupportedException();

        public Task AddAsync(Membership m, CancellationToken ct) => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private static (MembershipConsumeAdapter Adapter, Membership Membership) Build(int visits = 5)
    {
        var membership = Membership.Create(
            Tenant, new MembershipClientId(Guid.NewGuid()), "Monthly", visits,
            LastValidDay.AddDays(-30), LastValidDay, purchasedAt: LastValidDay.AddDays(-30));

        var studioTime = new StudioTime(new ConfigurationBuilder().Build(), new FixedClock(SealedAt));
        var adapter = new MembershipConsumeAdapter(new ConsumeVisitHandler(new SingleMembershipRepository(membership)), studioTime);
        return (adapter, membership);
    }

    [Fact]
    public async Task AClassHeldOnTheLastValidDay_IsDrawnEvenThoughTheSealHappensTwoDaysLater()
    {
        var (adapter, membership) = Build();
        var attendanceId = Guid.NewGuid();

        await adapter.ConsumeVisitAsync(Tenant, membership.Id.Value, attendanceId, Guid.NewGuid(), null, ClassEndedAt, CancellationToken.None);

        Assert.Equal(4, membership.RemainingVisits);
        Assert.Contains(membership.ConsumedVisits, c => c.AttendanceId == attendanceId);
    }

    [Fact]
    public async Task AClassHeldAfterTheLastValidDay_IsStillRefused()
    {
        var (adapter, membership) = Build();
        var classOnTheNextDay = ClassEndedAt.AddDays(1);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            adapter.ConsumeVisitAsync(Tenant, membership.Id.Value, Guid.NewGuid(), Guid.NewGuid(), null, classOnTheNextDay, CancellationToken.None));

        Assert.Equal("membership.expired", ex.Message);
        Assert.Equal(5, membership.RemainingVisits);
    }
}

using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Adapters;
using FlowOS.Web.Booking;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Component;

// #2638 — THE THREE STATES, and the whole bug is in the first one.
//
// `IsMembershipValidAsync` answered `Any(m => m.Status == "Active")`. A client with NO membership therefore
// got `false` — which is the honest answer to the question the method NAME asked, and the wrong answer to the
// question the caller was really asking. So `PromoteFromWaitlistHandler` skipped them, ran out of queue, and
// promoted nobody: a studio whose clients pay per class could never move its waitlist. Ever.
//
// Meanwhile the same adapter's `ValidateForBookingAsync` opens with `if (membershipId is null) return true;`
// — that same person may simply walk up and BOOK the class. Two doors, two rules, the stricter one on the
// door nobody can see.
public sealed class WaitlistPromotionEligibilityTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly Guid Client = Guid.NewGuid();
    private static readonly Guid Slot = Guid.NewGuid();

    // The defect, stated as the test that would have caught it.
    [Fact]
    public async Task AClientWithNoMembershipAtAll_IsEligible_BecauseTheyCanSimplyPayForTheClass()
    {
        var adapter = AdapterOver([]);

        Assert.True(await adapter.IsEligibleForPromotionAsync(Tenant, Client, CancellationToken.None));
    }

    [Fact]
    public async Task AClientWithAnActiveMembership_IsEligible()
    {
        var adapter = AdapterOver([Active()]);

        Assert.True(await adapter.IsEligibleForPromotionAsync(Tenant, Client, CancellationToken.None));
    }

    // Unchanged, and deliberately so: this is the case the check was written for — a membership that lapsed
    // WHILE the person waited. The seat goes to the next person rather than to someone who cannot draw on it.
    [Fact]
    public async Task AClientWhoseOnlyMembershipIsSuspended_IsSkipped()
    {
        var suspended = Active();
        suspended.Suspend("test");

        var adapter = AdapterOver([suspended]);

        Assert.False(await adapter.IsEligibleForPromotionAsync(Tenant, Client, CancellationToken.None));
    }

    // #8655 — expiry is derived from ValidUntil and never stored: nothing writes an Expired status, so a
    // membership past its term still reads Active. Control: eligibility read from Status would answer true.
    [Fact]
    public async Task AClientWhoseOnlyMembershipIsPastItsTerm_IsSkipped_WithoutAnyStatusChange()
    {
        var lapsed = Lapsed();

        Assert.Equal(MembershipStatus.Active, lapsed.Status);

        var adapter = AdapterOver([lapsed]);

        Assert.False(await adapter.IsEligibleForPromotionAsync(Tenant, Client, CancellationToken.None));
    }

    [Fact]
    public async Task AClientWhoseOnlyMembershipIsSuspendedAndPastItsTerm_IsSkipped()
    {
        var lapsed = Lapsed();
        lapsed.Suspend("test");

        var adapter = AdapterOver([lapsed]);

        Assert.False(await adapter.IsEligibleForPromotionAsync(Tenant, Client, CancellationToken.None));
    }

    // Resumed after the last day: Active by status, unusable by IsValidOn.
    [Fact]
    public async Task AClientWhoseOnlyMembershipWasResumedAfterItsTerm_IsSkipped()
    {
        var lapsed = Lapsed();
        lapsed.Suspend("test");
        lapsed.Resume(new DateTimeOffset(2020, 3, 1, 9, 0, 0, TimeSpan.Zero));

        Assert.Equal(MembershipStatus.Active, lapsed.Status);

        var adapter = AdapterOver([lapsed]);

        Assert.False(await adapter.IsEligibleForPromotionAsync(Tenant, Client, CancellationToken.None));
    }

    // Having a lapsed membership does not condemn you: one live membership is enough.
    [Fact]
    public async Task AClientWithAMembershipPastItsTerm_AndALiveOne_IsEligible()
    {
        var adapter = AdapterOver([Lapsed(), Active()]);

        Assert.True(await adapter.IsEligibleForPromotionAsync(Tenant, Client, CancellationToken.None));
    }

    // #3096 — the case that could not happen while nobody called this method, and broke the moment
    // somebody did.
    //
    // An unlimited membership carries RemainingVisits = 0 BY CONSTRUCTION (Membership.cs:135), and is
    // usable precisely because `IsValidOn` reads `(IsUnlimited || RemainingVisits > 0)`. The old
    // `if (RemainingVisits <= 0) throw` in this adapter therefore refused every unlimited holder — it just
    // never ran, because no booking path passed a membership id (#3093). Threading the id through is what
    // would have shipped it.
    [Fact]
    public async Task AnUnlimitedMembership_CanBook_EvenThoughItHasNoVisitCounter()
    {
        var unlimited = Membership.Create(
            Tenant, new MembershipClientId(Client), "Unlimited", visits: 0,
            validFrom: DateTimeOffset.UtcNow.AddDays(-1), validUntil: DateTimeOffset.UtcNow.AddDays(30),
            isUnlimited: true);

        Assert.Equal(0, unlimited.RemainingVisits);   // the trap, stated

        var adapter = AdapterOver([unlimited]);

        Assert.True(await adapter.ValidateForBookingAsync(Tenant, unlimited.Id.Value, Slot, CancellationToken.None));
    }

    // The counted membership still works, and this is the pair that proves the deletion was a DELETION of
    // dead code rather than a hole: eligibility is still decided, just by the aggregate.
    [Fact]
    public async Task ACountedMembershipWithVisitsLeft_CanBook()
    {
        var counted = Active();
        var adapter = AdapterOver([counted]);

        Assert.True(await adapter.ValidateForBookingAsync(Tenant, counted.Id.Value, Slot, CancellationToken.None));
    }

    // And a spent one is still refused — by `IsValidOn`, which is what makes the removed Web-side check
    // redundant rather than missed. If this ever goes green-by-absence, eligibility has moved and nobody
    // said so.
    [Fact]
    public async Task ACountedMembershipWithNoVisitsLeft_IsStillRefused()
    {
        var spent = Membership.Create(
            Tenant, new MembershipClientId(Client), "One class", visits: 1,
            validFrom: DateTimeOffset.UtcNow.AddDays(-1), validUntil: DateTimeOffset.UtcNow.AddDays(30));
        spent.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), DateOnly.FromDateTime(DateTime.UtcNow), DateTimeOffset.UtcNow);

        var adapter = AdapterOver([spent]);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => adapter.ValidateForBookingAsync(Tenant, spent.Id.Value, Slot, CancellationToken.None));
        Assert.Equal("membership.expired", ex.Message);
    }

    private static Membership Lapsed() => Membership.Create(
        Tenant, new MembershipClientId(Client), "Lapsed", visits: 10,
        validFrom: new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), validUntil: new DateTimeOffset(2020, 2, 1, 0, 0, 0, TimeSpan.Zero));

    private static Membership Active(PlanScope scope = PlanScopes.Default) => Membership.Create(
        Tenant, new MembershipClientId(Client), "Demo", visits: 10,
        validFrom: DateTimeOffset.UtcNow.AddDays(-1), validUntil: DateTimeOffset.UtcNow.AddDays(30), scope: scope);

    private static MembershipValidationAdapter AdapterOver(List<Membership> memberships, ISlotFormatLookup? slotFormat = null)
    {
        var repo = new FakeMemberships(memberships);
        return new MembershipValidationAdapter(
            new GetActiveMembershipQueryHandler(repo),
            new GetClientMembershipsQueryHandler(repo),
            new StudioTime(new ConfigurationBuilder().Build()),
            slotFormat ?? FixedSlotFormat.Group);
    }

    private sealed class FakeMemberships : IMembershipRepository
    {
        private readonly List<Membership> _memberships;

        public FakeMemberships(List<Membership> memberships) => _memberships = memberships;

        public Task<IReadOnlyList<Membership>> GetSharedAcrossTenantsAsync(IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Membership>>([]);
        public void TouchForConcurrency(Membership membership) { }
        public Task<IReadOnlyList<Membership>> GetSharedWithClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<Membership>>(_memberships.Where(m => m.TenantId == tenantId && m.Members.Any(x => x.ClientId == clientId)).ToList());

        public Task<IReadOnlyList<Membership>> GetByClientAsync(
            TenantId tenantId, MembershipClientId clientId, int skip, int take, CancellationToken ct)
        {
            // The negative-OFFSET bug (#2602) lived exactly here: a hand-built PageRequest(0, n) produced
            // skip = -n, and Postgres refused it. An in-memory fake would have happily Skipped(-10), which is
            // why no test saw it — so this one refuses too.
            Assert.True(skip >= 0, $"skip must never be negative (was {skip}) — see PageRequest (#2602).");

            return Task.FromResult<IReadOnlyList<Membership>>(_memberships.Skip(skip).Take(take).ToList());
        }

        public Task<IReadOnlyList<Membership>> GetByClientsAsync(
            TenantId tenantId, IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<Membership>> GetExpiringCandidatesAsync(TenantId tenantId, DateTimeOffset notBefore, DateTimeOffset endsOnOrBefore, int maxRemainingVisits, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, int>> CountActiveBySourcePlanAsync(TenantId tenantId, DateTimeOffset notBefore, CancellationToken ct) => Task.FromResult<IReadOnlyDictionary<Guid, int>>(new Dictionary<Guid, int>());
        public Task<int> CountByClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken ct)
            => Task.FromResult(_memberships.Count);

        public Task<Membership?> FindByDrawnAttendanceAsync(TenantId tenantId, Guid attendanceId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> GetDrawnAttendanceIdsAsync(TenantId tenantId, IReadOnlyCollection<Guid> attendanceIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<Membership?> FindAsync(MembershipId id, TenantId tenantId, CancellationToken ct)
            => Task.FromResult(_memberships.FirstOrDefault(m => m.Id == id));

        public Task<IReadOnlyList<Membership>> GetExpiringInWindowAsync(
            TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<Membership>> GetByClientsAcrossTenantsAsync(IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken ct)
            => throw new NotSupportedException();

        public Task AddAsync(Membership membership, CancellationToken ct) => throw new NotSupportedException();

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    // ── #6812 — the backstop behind UsableMembershipLookup's selection ───

    [Fact]
    public async Task AMembershipThatDoesNotCoverIndividualSessions_IsRefusedForAnIndividualSlot()
    {
        var groupOnly = Active();
        var adapter = AdapterOver([groupOnly], FixedSlotFormat.Individual);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => adapter.ValidateForBookingAsync(Tenant, groupOnly.Id.Value, Slot, CancellationToken.None));
        Assert.Equal("membership.does_not_cover_individual_session", ex.Message);
    }

    [Fact]
    public async Task AMembershipThatCoversIndividualSessions_CanBookAnIndividualSlot()
    {
        var covering = Membership.Create(
            Tenant, new MembershipClientId(Client), "Covers", visits: 10,
            validFrom: DateTimeOffset.UtcNow.AddDays(-1), validUntil: DateTimeOffset.UtcNow.AddDays(30),
            scope: PlanScope.Group | PlanScope.Individual);
        var adapter = AdapterOver([covering], FixedSlotFormat.Individual);

        Assert.True(await adapter.ValidateForBookingAsync(Tenant, covering.Id.Value, Slot, CancellationToken.None));
    }

    [Fact]
    public async Task AMembershipThatDoesNotCoverIndividualSessions_StillBooksAGroupSlot()
    {
        var groupOnly = Active();
        var adapter = AdapterOver([groupOnly], FixedSlotFormat.Group);

        Assert.True(await adapter.ValidateForBookingAsync(Tenant, groupOnly.Id.Value, Slot, CancellationToken.None));
    }

    [Fact]
    public async Task AGroupOnlyMembership_IsRefusedForAnEventsClass_WithTheClassError()
    {
        var groupOnly = Active();
        var adapter = AdapterOver([groupOnly], new FixedSlotFormat(PlanScope.EventsAndWorkshops));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => adapter.ValidateForBookingAsync(Tenant, groupOnly.Id.Value, Slot, CancellationToken.None));
        Assert.Equal("membership.does_not_cover_class", ex.Message);
    }

    [Fact]
    public async Task AGroupMembership_StillBooksAnOnlineGroupClass_AndAnOnlineOnlyOneDoesToo()
    {
        var online = new FixedSlotFormat(PlanScope.Group | PlanScope.Online);
        var groupOnly = Active();
        var onlineOnly = Active(PlanScope.Online);

        Assert.True(await AdapterOver([groupOnly], online).ValidateForBookingAsync(Tenant, groupOnly.Id.Value, Slot, CancellationToken.None));
        Assert.True(await AdapterOver([onlineOnly], online).ValidateForBookingAsync(Tenant, onlineOnly.Id.Value, Slot, CancellationToken.None));
    }
}

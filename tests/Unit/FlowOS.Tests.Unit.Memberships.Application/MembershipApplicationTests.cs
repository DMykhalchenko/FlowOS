using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;
using BkgBookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BkgClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BkgSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Memberships.Application;

file sealed class FakeMembershipRepository : IMembershipRepository
{
    private readonly List<Membership> _store = [];
    public Task<Membership?> FindAsync(MembershipId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(m => m.Id == id && m.TenantId == tenantId));
    public Task<IReadOnlyList<Membership>> GetExpiringInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Membership>>(_store.Where(m => m.TenantId == tenantId && m.ValidUntil >= from && m.ValidUntil <= to).OrderBy(m => m.ValidUntil).ToList());

    public Task<IReadOnlyList<Membership>> GetByClientAsync(TenantId tenantId, MembershipClientId clientId, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Membership>>(_store.Where(m => m.TenantId == tenantId && m.ClientId == clientId).Skip(skip).Take(take).ToList());
    public Task<int> CountByClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken ct)
        => Task.FromResult(_store.Count(m => m.TenantId == tenantId && m.ClientId == clientId));
    public Task<IReadOnlyList<Membership>> GetByClientsAsync(TenantId tenantId, IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Membership>>(_store.Where(m => m.TenantId == tenantId && clientIds.Contains(m.ClientId)).ToList());
    public Task<IReadOnlyList<Membership>> GetByClientsAcrossTenantsAsync(IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Membership>>(_store.Where(m => clientIds.Contains(m.ClientId)).ToList());
    public Task AddAsync(Membership m, CancellationToken ct) { _store.Add(m); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file sealed class FakeBookingRepository : IBookingRepository
{
    private readonly List<BookingAggregate> _store = [];
    public Task<BookingAggregate?> FindAsync(BkgBookingId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(b => b.Id == id && b.TenantId == tenantId));
    public Task<IReadOnlyList<BookingAggregate>> GetBySlotIdsAsync(IReadOnlyCollection<BkgSlotId> slotIds, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<BookingAggregate>>([]);

    public Task<IReadOnlyList<BookingAggregate>> GetByClientAsync(TenantId t, BkgClientId c, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<BookingAggregate>>(_store.Where(b => b.TenantId == t && b.ClientId == c).Skip(skip).Take(take).ToList());
    public Task<int> CountByClientAsync(TenantId t, BkgClientId c, CancellationToken ct)
        => Task.FromResult(_store.Count(b => b.TenantId == t && b.ClientId == c));
    public Task<IReadOnlyList<BookingAggregate>> GetByClientAcrossTenantsAsync(BkgClientId c, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<BookingAggregate>>(_store.Where(b => b.ClientId == c).ToList());
    public Task<int> CountConfirmedByClientAsync(TenantId t, BkgClientId c, CancellationToken ct)
        => Task.FromResult(_store.Count(b => b.TenantId == t && b.ClientId == c && b.Status == BookingStatus.Confirmed));
    public Task<IReadOnlyList<BkgSlotId>> GetConfirmedSlotIdsByClientAsync(TenantId t, BkgClientId c, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<BkgSlotId>>(
            _store.Where(b => b.TenantId == t && b.ClientId == c && b.Status == BookingStatus.Confirmed)
                  .Select(b => b.SlotId).Distinct().ToList());
    public Task<bool> HasActiveBookingForSlotAsync(TenantId t, BkgClientId c, BkgSlotId s, CancellationToken ct)
        => Task.FromResult(_store.Any(b => b.TenantId == t && b.ClientId == c && b.SlotId == s && b.Status != BookingStatus.Cancelled));
    // #5159 — the venue-less counterpart. This suite is about memberships and never books on the
    // PlatformActor axis, so it throws rather than answering `false`: a fabricated "no existing
    // booking" would let a future wiring change reach here and pass.
    public Task<bool> HasActiveBookingForSlotByActorAsync(PlatformActorId actorId, BkgSlotId slotId, CancellationToken ct)
        => throw new NotSupportedException();
    // #6092, DEC-137 §4 — the account-merge re-point step, unexercised in this suite.
    public Task<IReadOnlyList<BookingAggregate>> FindByActorSubjectAsync(PlatformActorId actorId, CancellationToken ct)
        => throw new NotSupportedException();
    public Task<IReadOnlyDictionary<BkgSlotId, int>> CountConfirmedForSlotsAsync(IReadOnlyCollection<BkgSlotId> slotIds, CancellationToken ct)
        => Task.FromResult<IReadOnlyDictionary<BkgSlotId, int>>(new Dictionary<BkgSlotId, int>());
    public Task<int> CountConfirmedForSlotAsync(TenantId t, BkgSlotId s, CancellationToken ct)
        => Task.FromResult(_store.Count(b => b.TenantId == t && b.SlotId == s && b.Status == BookingStatus.Confirmed));
    public Task<IReadOnlyDictionary<BkgClientId, IReadOnlyList<BkgSlotId>>> GetActiveSlotIdsByClientsAsync(TenantId t, IReadOnlyCollection<BkgClientId> c, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<BookingAggregate>> GetBySlotAsync(TenantId t, BkgSlotId s, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<BookingAggregate>>(_store.Where(b => b.TenantId == t && b.SlotId == s).OrderBy(b => b.Id).ToList());
    public Task AddAsync(BookingAggregate b, CancellationToken ct) { _store.Add(b); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    public Task<TResult> ExecuteUnderSlotCapacityLockAsync<TResult>(BkgSlotId slotId, Func<CancellationToken, Task<TResult>> work, CancellationToken ct) => work(ct);
}

file sealed class FakeMembershipPlanRepository : IMembershipPlanRepository
{
    private readonly List<MembershipPlan> _store = [];
    public Task<MembershipPlan?> FindAsync(MembershipPlanId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.Id == id && p.TenantId == tenantId));
    public Task<IReadOnlyList<MembershipPlan>> GetActiveAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<MembershipPlan>>(_store.Where(p => p.TenantId == tenantId && p.IsActive).ToList());
    public Task<IReadOnlyList<MembershipPlan>> GetAllAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<MembershipPlan>>(_store.Where(p => p.TenantId == tenantId).ToList());
    public Task AddAsync(MembershipPlan plan, CancellationToken ct) { _store.Add(plan); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file sealed class FakeMembershipPurchaseRepository : IMembershipPurchaseRepository
{
    private readonly List<MembershipPurchase> _store = [];
    public Task<MembershipPurchase?> FindAsync(MembershipPurchaseId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.Id == id && p.TenantId == tenantId));
    // #3741 — the newest attempt, mirroring the EF ordering (RequestedAt descending) rather than store order,
    // so a test that depends on WHICH attempt comes back agrees with production.
    public Task<MembershipPurchase?> FindLatestForPlanAsync(
        TenantId tenantId, MembershipClientId clientId, MembershipPlanId planId, CancellationToken ct)
        => Task.FromResult(_store
            .Where(p => p.TenantId == tenantId && p.ClientId == clientId && p.PlanId == planId)
            .OrderByDescending(p => p.RequestedAt)
            .FirstOrDefault());
    public Task AddAsync(MembershipPurchase purchase, CancellationToken ct) { _store.Add(purchase); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file sealed class FakeMembershipValidationPort : IMembershipValidationPort
{
    public bool ShouldThrow { get; set; }
    public Task<bool> ValidateForBookingAsync(TenantId tenantId, Guid? membershipId, Guid slotId, CancellationToken ct)
    {
        if (ShouldThrow) throw new InvalidOperationException("membership.expired");
        return Task.FromResult(true);
    }

    public Task<bool> IsEligibleForPromotionAsync(TenantId tenantId, Guid clientId, CancellationToken ct)
        => Task.FromResult(!ShouldThrow);
}

file sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

public sealed class MembershipApplicationTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly MembershipClientId Client = MembershipClientId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static async Task<Membership> ActiveMembershipAsync(IMembershipRepository repo, int visits = 5)
    {
        var m = Membership.Create(Tenant, Client, "Monthly", visits, Now.AddDays(-1), Now.AddMonths(1));
        await repo.AddAsync(m, CancellationToken.None);
        return m;
    }

    // ── CreateMembershipHandler ─────────────────────────────────────────

    [Fact]
    public async Task CreateMembership_ValidInput_ReturnsActiveDto()
    {
        var repo = new FakeMembershipRepository();
        var dto = await new CreateMembershipHandler(repo).HandleAsync(
            new CreateMembershipCommand(Tenant, Client, "Monthly", 10, Now, Now.AddMonths(1)),
            CancellationToken.None);
        Assert.Equal("Active", dto.Status);
        Assert.Equal(10, dto.RemainingVisits);
    }

    [Fact]
    public async Task CreateMembership_Unlimited_IgnoresVisits_ReturnsActiveDto()
    {
        var repo = new FakeMembershipRepository();
        var dto = await new CreateMembershipHandler(repo).HandleAsync(
            new CreateMembershipCommand(Tenant, Client, "Unlimited", 0, Now, Now.AddMonths(1), IsUnlimited: true),
            CancellationToken.None);
        Assert.Equal("Active", dto.Status);
        Assert.Equal(0, dto.RemainingVisits);
    }

    [Fact]
    public async Task CreateMembership_InvalidVisits_Throws()
    {
        var repo = new FakeMembershipRepository();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CreateMembershipHandler(repo).HandleAsync(
                new CreateMembershipCommand(Tenant, Client, "Plan", 0, Now, Now.AddMonths(1)),
                CancellationToken.None));
    }

    // ── SuspendMembershipHandler ────────────────────────────────────────

    [Fact]
    public async Task SuspendMembership_Active_ReturnsSuspendedDto()
    {
        var repo = new FakeMembershipRepository();
        var m = await ActiveMembershipAsync(repo);
        var dto = await new SuspendMembershipHandler(repo).HandleAsync(
            new SuspendMembershipCommand(Tenant, m.Id, "non_payment"), CancellationToken.None);
        Assert.Equal("Suspended", dto.Status);
    }

    [Fact]
    public async Task SuspendMembership_NotFound_Throws()
    {
        var repo = new FakeMembershipRepository();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SuspendMembershipHandler(repo).HandleAsync(
                new SuspendMembershipCommand(Tenant, MembershipId.New(), "reason"), CancellationToken.None));
    }

    // ── ResumeMembershipHandler (#8676) ─────────────────────────────────

    private static readonly DateTimeOffset ResumeClock = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ResumeMembership_Suspended_ReturnsActiveDto_AndStampsTheEventWithTheClock()
    {
        var repo = new FakeMembershipRepository();
        var m = await ActiveMembershipAsync(repo);
        m.Suspend("non_payment");

        var dto = await new ResumeMembershipHandler(repo, new FixedClock(ResumeClock)).HandleAsync(
            new ResumeMembershipCommand(Tenant, m.Id), CancellationToken.None);

        Assert.Equal("Active", dto.Status);
        Assert.Equal(ResumeClock, Assert.Single(m.DomainEvents.OfType<MembershipResumed>()).OccurredAt);
    }

    [Fact]
    public async Task ResumeMembership_NotFound_Throws()
    {
        var repo = new FakeMembershipRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ResumeMembershipHandler(repo, new FixedClock(ResumeClock)).HandleAsync(
                new ResumeMembershipCommand(Tenant, MembershipId.New()), CancellationToken.None));

        Assert.Equal("membership.not_found", ex.Message);
    }

    [Fact]
    public async Task ResumeMembership_WrongTenant_NotFound_AndTheMembershipStaysSuspended()
    {
        var repo = new FakeMembershipRepository();
        var m = await ActiveMembershipAsync(repo);
        m.Suspend("non_payment");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ResumeMembershipHandler(repo, new FixedClock(ResumeClock)).HandleAsync(
                new ResumeMembershipCommand(TenantId.New(), m.Id), CancellationToken.None));

        Assert.Equal("membership.not_found", ex.Message);
        Assert.Equal(MembershipStatus.Suspended, m.Status);
        Assert.Empty(m.DomainEvents.OfType<MembershipResumed>());
    }

    [Fact]
    public async Task ResumeMembership_Expired_IsRefusedWithAlreadyExpired()
    {
        var repo = new FakeMembershipRepository();
        var m = await ActiveMembershipAsync(repo);
        m.MarkExpired(ResumeClock);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ResumeMembershipHandler(repo, new FixedClock(ResumeClock)).HandleAsync(
                new ResumeMembershipCommand(Tenant, m.Id), CancellationToken.None));

        Assert.Equal("membership.already_expired", ex.Message);
    }

    // ── UpdateMembershipHandler (#1414) ─────────────────────────────────

    [Fact]
    public async Task UpdateMembership_ExistingMembership_AppliesChanges()
    {
        var repo = new FakeMembershipRepository();
        var m = await ActiveMembershipAsync(repo, visits: 5);
        var from = Now.AddDays(1);
        var until = Now.AddMonths(2);

        var dto = await new UpdateMembershipHandler(repo).HandleAsync(
            new UpdateMembershipCommand(Tenant, m.Id, "Quarterly", 20, false, from, until), CancellationToken.None);

        Assert.Equal("Quarterly", dto.PlanName);
        Assert.Equal(20, dto.RemainingVisits);
    }

    [Fact]
    public async Task UpdateMembership_NotFound_Throws()
    {
        var repo = new FakeMembershipRepository();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new UpdateMembershipHandler(repo).HandleAsync(
                new UpdateMembershipCommand(Tenant, MembershipId.New(), "Plan", 5, false, Now, Now.AddMonths(1)),
                CancellationToken.None));
        Assert.Equal("membership.not_found", ex.Message);
    }

    [Fact]
    public async Task UpdateMembership_WrongTenant_NotFound()
    {
        var repo = new FakeMembershipRepository();
        var m = await ActiveMembershipAsync(repo);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new UpdateMembershipHandler(repo).HandleAsync(
                new UpdateMembershipCommand(TenantId.New(), m.Id, "Plan", 5, false, Now, Now.AddMonths(1)),
                CancellationToken.None));
        Assert.Equal("membership.not_found", ex.Message);
    }

    // ── GetMembershipForEditHandler (#1414) ─────────────────────────────

    [Fact]
    public async Task GetMembershipForEdit_ExistingMembership_ReturnsEditableFields()
    {
        var repo = new FakeMembershipRepository();
        var m = await ActiveMembershipAsync(repo, visits: 7);

        var dto = await new GetMembershipForEditHandler(repo).HandleAsync(
            new GetMembershipForEditQuery(Tenant, m.Id), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal("Monthly", dto!.PlanName);
        Assert.Equal(7, dto.RemainingVisits);
        Assert.False(dto.IsUnlimited);
    }

    [Fact]
    public async Task GetMembershipForEdit_WrongTenant_ReturnsNull()
    {
        var repo = new FakeMembershipRepository();
        var m = await ActiveMembershipAsync(repo);

        var dto = await new GetMembershipForEditHandler(repo).HandleAsync(
            new GetMembershipForEditQuery(TenantId.New(), m.Id), CancellationToken.None);

        Assert.Null(dto);
    }

    // ── ConsumeVisitHandler ─────────────────────────────────────────────

    [Fact]
    public async Task ConsumeVisit_DecrementsBalance()
    {
        var repo = new FakeMembershipRepository();
        var m = await ActiveMembershipAsync(repo, visits: 3);
        var dto = await new ConsumeVisitHandler(repo).HandleAsync(
            new ConsumeVisitCommand(
                Tenant, m.Id, Guid.NewGuid(), Guid.NewGuid(), DateOnly.FromDateTime(DateTimeOffset.UtcNow.UtcDateTime)),
            CancellationToken.None);
        Assert.Equal(2, dto.RemainingVisits);
    }

    // ── RequestMembershipPurchaseHandler / GetMembershipPurchaseStateQueryHandler (#3734) ─

    private static MembershipPlan ActivePlan(long price = 120_000) =>
        MembershipPlan.Create(Tenant, "8 занять", 8, false, 30, price);

    [Fact]
    public async Task RequestPurchase_ActivePlan_ReturnsRequestedDto()
    {
        var plans = new FakeMembershipPlanRepository();
        var plan = ActivePlan();
        await plans.AddAsync(plan, CancellationToken.None);
        var purchases = new FakeMembershipPurchaseRepository();

        var dto = await new RequestMembershipPurchaseHandler(plans, purchases).HandleAsync(
            new RequestMembershipPurchaseCommand(Tenant, Client, plan.Id), CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
        Assert.Equal(plan.PriceKopecks, dto.PriceKopecks);
    }

    [Fact]
    public async Task RequestPurchase_UnknownPlan_Throws()
    {
        var plans = new FakeMembershipPlanRepository();
        var purchases = new FakeMembershipPurchaseRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RequestMembershipPurchaseHandler(plans, purchases).HandleAsync(
                new RequestMembershipPurchaseCommand(Tenant, Client, MembershipPlanId.New()), CancellationToken.None));
        Assert.Equal("membership.plan_not_found", ex.Message);
    }

    [Fact]
    public async Task RequestPurchase_CrossTenantPlan_TreatedAsNotFound()
    {
        var plans = new FakeMembershipPlanRepository();
        var plan = ActivePlan();
        await plans.AddAsync(plan, CancellationToken.None);
        var purchases = new FakeMembershipPurchaseRepository();

        // A PlanId that is real, just not this tenant's — a crafted id from another studio's checkout.
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RequestMembershipPurchaseHandler(plans, purchases).HandleAsync(
                new RequestMembershipPurchaseCommand(TenantId.New(), Client, plan.Id), CancellationToken.None));
        Assert.Equal("membership.plan_not_found", ex.Message);
    }

    [Fact]
    public async Task RequestPurchase_InactivePlan_Throws()
    {
        var plans = new FakeMembershipPlanRepository();
        var plan = ActivePlan();
        plan.Deactivate();
        await plans.AddAsync(plan, CancellationToken.None);
        var purchases = new FakeMembershipPurchaseRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RequestMembershipPurchaseHandler(plans, purchases).HandleAsync(
                new RequestMembershipPurchaseCommand(Tenant, Client, plan.Id), CancellationToken.None));
        // MembershipPurchase.Request is the only place this is decided (review on #3815) — see
        // RequestMembershipPurchaseCommand.cs for why the handler must not duplicate the check.
        Assert.Equal("membership.plan_not_available", ex.Message);
    }

    [Fact]
    public async Task RequestPurchase_ClientAlreadyHasActiveMembership_DoesNotRefuse()
    {
        // Owner ruling on #3642: stacking is allowed. An existing active Membership for this client must
        // not block a new purchase request.
        var membershipRepo = new FakeMembershipRepository();
        await ActiveMembershipAsync(membershipRepo);

        var plans = new FakeMembershipPlanRepository();
        var plan = ActivePlan();
        await plans.AddAsync(plan, CancellationToken.None);
        var purchases = new FakeMembershipPurchaseRepository();

        var dto = await new RequestMembershipPurchaseHandler(plans, purchases).HandleAsync(
            new RequestMembershipPurchaseCommand(Tenant, Client, plan.Id), CancellationToken.None);

        Assert.Equal("Requested", dto.Status);
    }

    [Fact]
    public async Task GetPurchaseState_ExistingPurchase_ReturnsState()
    {
        var plan = ActivePlan();
        var purchase = MembershipPurchase.Request(plan, Client, Now);
        var purchases = new FakeMembershipPurchaseRepository();
        await purchases.AddAsync(purchase, CancellationToken.None);

        var state = await new GetMembershipPurchaseStateQueryHandler(purchases).HandleAsync(
            new GetMembershipPurchaseStateQuery(Tenant, purchase.Id), CancellationToken.None);

        Assert.NotNull(state);
        Assert.False(state!.IsResolved);
        Assert.Equal(plan.PriceKopecks, state.Purchase.PriceKopecks);
    }

    [Fact]
    public async Task GetPurchaseState_WrongTenant_ReturnsNull()
    {
        var plan = ActivePlan();
        var purchase = MembershipPurchase.Request(plan, Client, Now);
        var purchases = new FakeMembershipPurchaseRepository();
        await purchases.AddAsync(purchase, CancellationToken.None);

        var state = await new GetMembershipPurchaseStateQueryHandler(purchases).HandleAsync(
            new GetMembershipPurchaseStateQuery(TenantId.New(), purchase.Id), CancellationToken.None);

        Assert.Null(state);
    }

    [Fact]
    public async Task GetPurchaseState_Completed_IsResolved()
    {
        var plan = ActivePlan();
        var purchase = MembershipPurchase.Request(plan, Client, Now);
        purchase.Complete(MembershipId.New(), Now.AddMinutes(1));
        var purchases = new FakeMembershipPurchaseRepository();
        await purchases.AddAsync(purchase, CancellationToken.None);

        var state = await new GetMembershipPurchaseStateQueryHandler(purchases).HandleAsync(
            new GetMembershipPurchaseStateQuery(Tenant, purchase.Id), CancellationToken.None);

        Assert.NotNull(state);
        Assert.True(state!.IsResolved);
        Assert.Equal("Completed", state.Purchase.Status);
    }

    // ── GetLatestMembershipPurchaseForPlanQueryHandler (#3741) ──────────
    //
    // The read the storefront purchase page's resume-on-reload has no other way to get: on a cold load it
    // holds the slug, the plan and who is asking, and no purchase id.
    //
    // WHAT THESE DO NOT COVER, stated so nobody reads more into them: the predicate under test is the one in
    // FakeMembershipPurchaseRepository, not the EF translation in MembershipPurchaseRepository. The two are
    // written to match (same three-way filter, same RequestedAt-descending order) and the fake carries a note
    // saying so, but a divergence between them would leave these green. They fix the handler's CONTRACT —
    // scoped by tenant, client and plan; newest first; null for "no attempt" — which is what the page's
    // routing depends on.

    [Fact]
    public async Task GetLatestPurchaseForPlan_NoAttempt_ReturnsNull()
    {
        // "This is a first purchase" is an ANSWER, not a failure — the page shows the buy key.
        var purchases = new FakeMembershipPurchaseRepository();

        var dto = await new GetLatestMembershipPurchaseForPlanQueryHandler(purchases).HandleAsync(
            new GetLatestMembershipPurchaseForPlanQuery(Tenant, Client, MembershipPlanId.New()),
            CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task GetLatestPurchaseForPlan_SeveralAttempts_ReturnsTheNewest()
    {
        // Stacking is permitted (#3732), so a client may hold several attempts at one plan — a cancelled one
        // from last week and a live one from a minute ago. The newest is the one that decides what the page
        // shows; returning the oldest would strand a client on a cancelled attempt while their real,
        // unpaid one sat waiting for a checkout.
        var plan = ActivePlan();
        var purchases = new FakeMembershipPurchaseRepository();

        var older = MembershipPurchase.Request(plan, Client, Now.AddDays(-7));
        older.Cancel("payment.expired", Now.AddDays(-6));
        var newer = MembershipPurchase.Request(plan, Client, Now);

        await purchases.AddAsync(older, CancellationToken.None);
        await purchases.AddAsync(newer, CancellationToken.None);

        var dto = await new GetLatestMembershipPurchaseForPlanQueryHandler(purchases).HandleAsync(
            new GetLatestMembershipPurchaseForPlanQuery(Tenant, Client, plan.Id), CancellationToken.None);

        Assert.NotNull(dto);
        Assert.Equal(newer.Id.Value, dto!.Id);
        Assert.Equal("Requested", dto.Status);
    }

    [Fact]
    public async Task GetLatestPurchaseForPlan_AnotherPlansAttempt_IsNotReturned()
    {
        // Otherwise the page would resume a checkout for a plan the visitor is not looking at, and the
        // acquired reading would report one plan's purchase under another plan's name and price.
        var plan = ActivePlan();
        var otherPlan = MembershipPlan.Create(Tenant, "Безліміт", 0, true, 30, 300_000);
        var purchases = new FakeMembershipPurchaseRepository();
        await purchases.AddAsync(MembershipPurchase.Request(otherPlan, Client, Now), CancellationToken.None);

        var dto = await new GetLatestMembershipPurchaseForPlanQueryHandler(purchases).HandleAsync(
            new GetLatestMembershipPurchaseForPlanQuery(Tenant, Client, plan.Id), CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task GetLatestPurchaseForPlan_AnotherClientsAttempt_IsNotReturned()
    {
        // The ownership half of the page's return-URL check rests on this: a purchase id is an input, not a
        // credential, and this read is what decides whether it belongs to whoever is asking.
        var plan = ActivePlan();
        var purchases = new FakeMembershipPurchaseRepository();
        await purchases.AddAsync(
            MembershipPurchase.Request(plan, MembershipClientId.New(), Now), CancellationToken.None);

        var dto = await new GetLatestMembershipPurchaseForPlanQueryHandler(purchases).HandleAsync(
            new GetLatestMembershipPurchaseForPlanQuery(Tenant, Client, plan.Id), CancellationToken.None);

        Assert.Null(dto);
    }

    [Fact]
    public async Task GetLatestPurchaseForPlan_AnotherTenantsAttempt_IsNotReturned()
    {
        // Tenancy is a hard invariant, and this query is read on an ANONYMOUS-reachable route: without the
        // tenant predicate a plan id from another studio would surface that studio's purchase.
        var plan = ActivePlan();
        var purchases = new FakeMembershipPurchaseRepository();
        await purchases.AddAsync(MembershipPurchase.Request(plan, Client, Now), CancellationToken.None);

        var dto = await new GetLatestMembershipPurchaseForPlanQueryHandler(purchases).HandleAsync(
            new GetLatestMembershipPurchaseForPlanQuery(TenantId.New(), Client, plan.Id), CancellationToken.None);

        Assert.Null(dto);
    }

    // ── Booking membership gate ─────────────────────────────────────────

    [Fact]
    public async Task CreateBooking_WithValidMembership_Succeeds()
    {
        var bookingRepo = new FakeBookingRepository();
        var validation = new FakeMembershipValidationPort { ShouldThrow = false };
        var dto = await new CreateBookingHandler(bookingRepo, validation).HandleAsync(
            new CreateBookingCommand(Tenant, BkgClientId.New(), BkgSlotId.New(), 10, false, false, DateTimeOffset.UtcNow.AddHours(1), true, MembershipId: Guid.NewGuid()),
            CancellationToken.None);
        Assert.Equal("Confirmed", dto.Status);
    }

    [Fact]
    public async Task CreateBooking_WithInvalidMembership_Throws()
    {
        var bookingRepo = new FakeBookingRepository();
        var validation = new FakeMembershipValidationPort { ShouldThrow = true };
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CreateBookingHandler(bookingRepo, validation).HandleAsync(
                new CreateBookingCommand(Tenant, BkgClientId.New(), BkgSlotId.New(), 10, false, false, DateTimeOffset.UtcNow.AddHours(1), true, MembershipId: Guid.NewGuid()),
                CancellationToken.None));
    }

    [Fact]
    public async Task CreateBooking_WithoutMembership_SkipsGate()
    {
        var bookingRepo = new FakeBookingRepository();
        var dto = await new CreateBookingHandler(bookingRepo).HandleAsync(
            new CreateBookingCommand(Tenant, BkgClientId.New(), BkgSlotId.New(), 10, false, false, DateTimeOffset.UtcNow.AddHours(1), true),
            CancellationToken.None);
        Assert.Equal("Confirmed", dto.Status);
    }

    // ── GetClientMembershipsAcrossTenants: IsCurrentlyValid (#3090) ──────

    // The profile filtered on Status == "Active", which is only the FIRST of IsValidOn's conditions, so a
    // membership whose window has ended survived as one the student holds — Status never leaves Active
    // (MarkExpired has no production caller). The DTO now carries the aggregate's OWN IsValidOn verdict.
    // Control: a currently-valid membership is in the same result, so the assertion cannot pass by the
    // query simply returning nothing.
    [Fact]
    public async Task GetMembershipsAcrossTenants_ExpiredByDate_IsNotCurrentlyValid_WhileStatusStillReadsActive()
    {
        var repo = new FakeMembershipRepository();
        // Ended yesterday — Create leaves Status = Active (nothing flips it), so Status == "Active" is the
        // trap the old filter fell into.
        var expired = Membership.Create(Tenant, Client, "Lapsed", 5, Now.AddDays(-10), Now.AddDays(-1));
        var valid = Membership.Create(Tenant, Client, "Current", 5, Now.AddDays(-1), Now.AddMonths(1));
        await repo.AddAsync(expired, CancellationToken.None);
        await repo.AddAsync(valid, CancellationToken.None);

        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        var result = await new GetClientMembershipsAcrossTenantsQueryHandler(repo)
            .HandleAsync(new GetClientMembershipsAcrossTenantsQuery([Client], today), CancellationToken.None);

        var expiredDto = result.Single(m => m.Id == expired.Id.Value);
        var validDto = result.Single(m => m.Id == valid.Id.Value);

        // The exact contradiction the bug rode on: Status says Active, the domain says not usable.
        Assert.Equal("Active", expiredDto.Status);
        Assert.False(expiredDto.IsCurrentlyValid);
        Assert.True(validDto.IsCurrentlyValid);
    }
}

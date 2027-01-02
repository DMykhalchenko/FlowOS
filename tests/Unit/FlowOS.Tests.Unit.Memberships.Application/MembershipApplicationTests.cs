using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Application.Pagination;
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
    public Task<Membership?> FindByDrawnAttendanceAsync(TenantId tenantId, Guid attendanceId, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<IReadOnlyList<Guid>> GetDrawnAttendanceIdsAsync(TenantId tenantId, IReadOnlyCollection<Guid> attendanceIds, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<Membership?> FindAsync(MembershipId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(m => m.Id == id && m.TenantId == tenantId));
    public Task<IReadOnlyList<Membership>> GetExpiringInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Membership>>(_store.Where(m => m.TenantId == tenantId && m.ValidUntil >= from && m.ValidUntil <= to).OrderBy(m => m.ValidUntil).ToList());

    public Task<IReadOnlyList<Membership>> GetSharedAcrossTenantsAsync(IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Membership>>([]);
    public void TouchForConcurrency(Membership membership) { }
    public Task<IReadOnlyList<Membership>> GetSharedWithClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Membership>>(_store.Where(m => m.TenantId == tenantId && m.Members.Any(x => x.ClientId == clientId)).ToList());
    public Task<IReadOnlyList<Membership>> GetByClientAsync(TenantId tenantId, MembershipClientId clientId, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Membership>>(_store.Where(m => m.TenantId == tenantId && m.ClientId == clientId).Skip(skip).Take(take).ToList());
    public Task<IReadOnlyList<Membership>> GetExpiringCandidatesAsync(TenantId tenantId, DateTimeOffset notBefore, DateTimeOffset endsOnOrBefore, int maxRemainingVisits, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Membership>>(_store.Where(m => m.TenantId == tenantId).ToList());
    public Task<IReadOnlyDictionary<Guid, int>> CountActiveBySourcePlanAsync(TenantId tenantId, DateTimeOffset notBefore, CancellationToken ct)
        => Task.FromResult<IReadOnlyDictionary<Guid, int>>(_store
            .Where(m => m.TenantId == tenantId && m.SourcePlanId is not null && m.Status == MembershipStatus.Active && m.ValidUntil >= notBefore)
            .GroupBy(m => m.SourcePlanId!.Value).ToDictionary(g => g.Key, g => g.Count()));
    public Task<int> CountByClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken ct)
        => Task.FromResult(_store.Count(m => m.TenantId == tenantId && m.ClientId == clientId));
    public Task<IReadOnlyList<Membership>> GetByClientsAsync(TenantId tenantId, IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Membership>>(_store.Where(m => m.TenantId == tenantId && clientIds.Contains(m.ClientId)).ToList());
    public Task<IReadOnlyList<Membership>> GetByClientsAcrossTenantsAsync(IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Membership>>(_store.Where(m => clientIds.Contains(m.ClientId)).ToList());
    public Task AddAsync(Membership m, CancellationToken ct) { _store.Add(m); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file sealed class FakeMembershipExtensionPaymentRepository : IMembershipExtensionPaymentRepository
{
    private readonly List<MembershipExtensionPayment> _store = [];
    public int Count => _store.Count;
    public Task<MembershipExtensionPayment?> FindAsync(MembershipExtensionId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.Id == id && p.TenantId == tenantId));
    public Task AddAsync(MembershipExtensionPayment payment, CancellationToken ct) { _store.Add(payment); return Task.CompletedTask; }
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
    public Task<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingAttributionRow>> GetAttributionRowsForSlotsAsync(IReadOnlyCollection<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId> slotIds, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingAttributionRow>>([]);

    public Task<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingAttributionRow>> GetAttributionRowsAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenant, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct) => throw new NotSupportedException();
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
    // #7486 — the merge of two clients moves every booking of the retired one; unexercised in this suite.
    public Task<IReadOnlyList<BookingAggregate>> FindAllByClientAsync(TenantId tenantId, BkgClientId clientId, CancellationToken ct) => throw new NotSupportedException();
    public Task<bool> HasActiveBookingForSlotByClientAsync(TenantId tenantId, BkgClientId clientId, BkgSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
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
        TenantId tenantId, MembershipClientId clientId, MembershipPlanId planId, bool gift, CancellationToken ct)
        => Task.FromResult(_store
            .Where(p => p.TenantId == tenantId && p.ClientId == clientId && p.PlanId == planId && p.IsGift == gift)
            .OrderByDescending(p => p.RequestedAt)
            .FirstOrDefault());
    public Task<IReadOnlyList<MembershipPurchase>> FindAllByClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<MembershipPurchase>>(_store.Where(p => p.TenantId == tenantId && p.ClientId == clientId).ToList());
    public Task<long?> FindSalePriceKopecksAsync(TenantId tenantId, MembershipId membershipId, CancellationToken ct)
        => Task.FromResult(_store
            .Where(p => p.TenantId == tenantId && p.MembershipId == membershipId && p.Status == MembershipPurchaseStatus.Completed)
            .OrderByDescending(p => p.RequestedAt)
            .Select(p => (long?)p.PriceKopecks)
            .FirstOrDefault());
    public Task<IReadOnlyList<MembershipPurchase>> GetByGiftBuyerAsync(PlatformActorId buyer, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<MembershipPurchase>>(_store.Where(p => p.GiftBuyer == buyer).ToList());
    public Task<IReadOnlyList<MembershipPurchase>> GetGiftsOfBuyerAsync(PlatformActorId buyer, IReadOnlyCollection<MembershipPurchaseId> purchaseIds, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<MembershipPurchase>>(_store.Where(p => p.GiftBuyer == buyer && purchaseIds.Contains(p.Id)).ToList());
    public Task<IReadOnlyList<MembershipPurchase>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<MembershipPurchaseId> ids, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<MembershipPurchase>>(_store.Where(p => p.TenantId == tenantId && ids.Contains(p.Id)).ToList());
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

    // #10946 — issuing from a kind copies its terms: the pause allowance, and a first-visit start that issues the WIDEST window (DEC-419), as a purchase does.
    [Fact]
    public async Task CreateMembership_FromAKindWithFirstVisitStart_IssuesTheWidestWindow_AndOpensTheTerm()
    {
        var repo = new FakeMembershipRepository();
        var from = new DateTimeOffset(2026, 11, 20, 0, 0, 0, TimeSpan.Zero);

        var dto = await new CreateMembershipHandler(repo).HandleAsync(
            new CreateMembershipCommand(Tenant, Client, "8 visits", 8, from, from.AddDays(60), PauseDaysAllowed: 14, FirstVisitStartWithinDays: 7),
            CancellationToken.None);

        Assert.Equal(from.AddDays(67), dto.ValidUntil);
        Assert.Equal(new DateOnly(2026, 11, 27), dto.TermStartLatestOn);
        Assert.Equal(14, dto.PauseDaysAllowed);
    }

    [Fact]
    public async Task CreateMembership_WithoutKindTerms_StartsOnTheDay_WithNoPauseRule()
    {
        var dto = await new CreateMembershipHandler(new FakeMembershipRepository()).HandleAsync(
            new CreateMembershipCommand(Tenant, Client, "Own", 5, Now, Now.AddDays(30)),
            CancellationToken.None);

        Assert.Null(dto.TermStartLatestOn);
        Assert.Null(dto.PauseDaysAllowed);
        Assert.Equal(Now.AddDays(30).Date, dto.ValidUntil.Date);
    }

    [Fact]
    public async Task CreateMembership_FirstVisitStartOutOfRange_Throws()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CreateMembershipHandler(new FakeMembershipRepository()).HandleAsync(
                new CreateMembershipCommand(Tenant, Client, "Plan", 5, Now, Now.AddDays(30), FirstVisitStartWithinDays: 61),
                CancellationToken.None));

        Assert.Equal("membership.plan_first_visit_start_invalid", ex.Message);
    }

    // #10946 — «N активних» of the kinds list: per kind, the Active memberships not past their last day; no kind, no count.
    [Fact]
    public async Task ActiveCountsByPlan_CountsOnlyActiveAndRunning_PerKind_AndSkipsThoseWithNoKind()
    {
        var repo = new FakeMembershipRepository();
        var create = new CreateMembershipHandler(repo);
        var eight = Guid.NewGuid();
        var unlimited = Guid.NewGuid();

        await create.HandleAsync(new CreateMembershipCommand(Tenant, Client, "8", 8, Now, Now.AddDays(60), SourcePlanId: eight), CancellationToken.None);
        await create.HandleAsync(new CreateMembershipCommand(Tenant, Client, "8", 8, Now, Now.AddDays(60), SourcePlanId: eight), CancellationToken.None);
        await create.HandleAsync(new CreateMembershipCommand(Tenant, Client, "8 old", 8, Now.AddDays(-90), Now.AddDays(-30), SourcePlanId: eight), CancellationToken.None);
        await create.HandleAsync(new CreateMembershipCommand(Tenant, Client, "U", 0, Now, Now.AddDays(30), IsUnlimited: true, SourcePlanId: unlimited), CancellationToken.None);
        await create.HandleAsync(new CreateMembershipCommand(Tenant, Client, "Own", 5, Now, Now.AddDays(30)), CancellationToken.None);
        var suspended = await create.HandleAsync(new CreateMembershipCommand(Tenant, Client, "8 paused", 8, Now, Now.AddDays(60), SourcePlanId: unlimited), CancellationToken.None);
        await new SuspendMembershipHandler(repo).HandleAsync(new SuspendMembershipCommand(Tenant, new MembershipId(suspended.Id), "x"), CancellationToken.None);

        var counts = await new GetActiveMembershipCountsByPlanHandler(repo).HandleAsync(new GetActiveMembershipCountsByPlanQuery(Tenant, Now), CancellationToken.None);

        Assert.Equal(2, counts[eight]);
        Assert.Equal(1, counts[unlimited]);
        Assert.Equal(2, counts.Count);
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

    // ── GetExpiringMembershipsQueryHandler (#7332) ──────────────────────

    [Fact]
    public async Task GetExpiring_ReturnsOnlyExpiringOnes_SoonestFirst_AndOnlyOfTheTenant()
    {
        var repo = new FakeMembershipRepository();
        var today = DateOnly.FromDateTime(Now.UtcDateTime);
        DateTimeOffset At(int days) => new(today.AddDays(days).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var from = At(-10);

        var in5 = Membership.Create(Tenant, Client, "in5", 9, from, At(5));
        var in2 = Membership.Create(Tenant, Client, "in2", 9, from, At(2));
        var lastVisit = Membership.Create(Tenant, Client, "last", 1, from, At(60));
        var far = Membership.Create(Tenant, Client, "far", 9, from, At(60));
        var lapsed = Membership.Create(Tenant, Client, "lapsed", 9, from, At(-1));
        var paused = Membership.Create(Tenant, Client, "paused", 9, from, At(3));
        paused.Suspend("pause");
        var otherTenant = Membership.Create(TenantId.New(), Client, "other", 9, from, At(2));
        foreach (var m in new[] { in5, far, lapsed, paused, lastVisit, in2, otherTenant })
            await repo.AddAsync(m, CancellationToken.None);

        var result = await new GetExpiringMembershipsQueryHandler(repo).HandleAsync(
            new GetExpiringMembershipsQuery(Tenant, today), CancellationToken.None);

        Assert.Equal(["in2", "in5", "last"], result.Select(r => r.PlanName));
    }

    // ── ExtendMembershipHandler (#7601) ─────────────────────────────────

    [Fact]
    public async Task ExtendMembership_Active_MovesTheEnd_AndStampsTheEventWithTheClock()
    {
        var repo = new FakeMembershipRepository();
        var m = await ActiveMembershipAsync(repo);
        var newEnd = Now.AddMonths(3);

        var dto = await new ExtendMembershipHandler(repo, new FixedClock(ResumeClock)).HandleAsync(
            new ExtendMembershipCommand(Tenant, m.Id, newEnd), CancellationToken.None);

        Assert.Equal(DateOnly.FromDateTime(newEnd.UtcDateTime), m.ValidUntilDate);
        Assert.Equal(ResumeClock, Assert.Single(m.DomainEvents.OfType<MembershipExtended>()).OccurredAt);
        Assert.Equal(m.ValidUntil, dto.ValidUntil);
    }

    [Fact]
    public async Task ExtendMembership_NotLater_Throws_AndKeepsTheEnd()
    {
        var repo = new FakeMembershipRepository();
        var m = await ActiveMembershipAsync(repo);
        var before = m.ValidUntil;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ExtendMembershipHandler(repo, new FixedClock(ResumeClock)).HandleAsync(
                new ExtendMembershipCommand(Tenant, m.Id, before), CancellationToken.None));

        Assert.Equal("membership.extension_not_later", ex.Message);
        Assert.Equal(before, m.ValidUntil);
    }

    [Fact]
    public async Task ExtendMembership_WrongTenant_NotFound()
    {
        var repo = new FakeMembershipRepository();
        var m = await ActiveMembershipAsync(repo);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ExtendMembershipHandler(repo, new FixedClock(ResumeClock)).HandleAsync(
                new ExtendMembershipCommand(TenantId.New(), m.Id, Now.AddMonths(3)), CancellationToken.None));

        Assert.Equal("membership.not_found", ex.Message);
        Assert.Empty(m.DomainEvents.OfType<MembershipExtended>());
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

    // #9826 (D52-M5) — the bank confirmed the payment of an extension: recorded once, however many times the settlement is delivered, and only for this tenant's membership.
    [Fact]
    public async Task RecordMembershipExtensionPayment_IsIdempotentOnTheExtensionId()
    {
        var memberships = new FakeMembershipRepository();
        var membership = await ActiveMembershipAsync(memberships);
        var payments = new FakeMembershipExtensionPaymentRepository();
        var handler = new RecordMembershipExtensionPaymentHandler(memberships, payments);
        var extension = MembershipExtensionId.New();
        var command = new RecordMembershipExtensionPaymentCommand(Tenant, membership.Id, extension, 160_000, Now);

        Assert.True(await handler.HandleAsync(command, CancellationToken.None));
        Assert.False(await handler.HandleAsync(command, CancellationToken.None));

        Assert.Equal(1, payments.Count);
    }

    [Fact]
    public async Task RecordMembershipExtensionPayment_IgnoresAMembershipOfAnotherTenant()
    {
        var memberships = new FakeMembershipRepository();
        var membership = await ActiveMembershipAsync(memberships);
        var payments = new FakeMembershipExtensionPaymentRepository();

        var recorded = await new RecordMembershipExtensionPaymentHandler(memberships, payments).HandleAsync(
            new RecordMembershipExtensionPaymentCommand(TenantId.New(), membership.Id, MembershipExtensionId.New(), 160_000, Now), CancellationToken.None);

        Assert.False(recorded);
        Assert.Equal(0, payments.Count);
    }

    // #8314 (D52-M4) — the extension sheet starts from what the membership was SOLD for: the price of its completed purchase, nothing else.
    [Fact]
    public async Task GetMembershipSalePrice_IsThePriceOfTheCompletedPurchase_AndNullOtherwise()
    {
        var plan = ActivePlan();
        var purchases = new FakeMembershipPurchaseRepository();
        var completed = MembershipPurchase.Request(plan, Client, Now);
        var membership = Membership.Create(Tenant, Client, plan.Name, plan.VisitCount, Now, Now.AddDays(30));
        completed.Complete(membership.Id, Now);
        await purchases.AddAsync(completed, CancellationToken.None);
        var handler = new GetMembershipSalePriceQueryHandler(purchases);

        Assert.Equal(plan.PriceKopecks, await handler.HandleAsync(new GetMembershipSalePriceQuery(Tenant, membership.Id), CancellationToken.None));
        Assert.Null(await handler.HandleAsync(new GetMembershipSalePriceQuery(TenantId.New(), membership.Id), CancellationToken.None));
        Assert.Null(await handler.HandleAsync(new GetMembershipSalePriceQuery(Tenant, new MembershipId(Guid.NewGuid())), CancellationToken.None));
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
            new GetLatestMembershipPurchaseForPlanQuery(Tenant, Client, MembershipPlanId.New(), Gift: false),
            CancellationToken.None);

        Assert.Null(dto);
    }

    // #14120 — a gift is bought under the buyer's own card of a client and must not answer for their purchase, nor the other way round.
    [Fact]
    public async Task GetLatestPurchaseForPlan_OwnAndGift_AreAskedApart()
    {
        var purchases = new FakeMembershipPurchaseRepository();
        var plan = ActivePlan();
        plan.SetGiftOffer(6, Now);
        var own = MembershipPurchase.Request(plan, Client, Now.AddDays(-2));
        var gift = MembershipPurchase.RequestGift(plan, Client, PlatformActorId.New(), "Оля", wish: null, Now);
        await purchases.AddAsync(own, CancellationToken.None);
        await purchases.AddAsync(gift, CancellationToken.None);
        var handler = new GetLatestMembershipPurchaseForPlanQueryHandler(purchases);

        Assert.Equal(own.Id.Value, (await handler.HandleAsync(new GetLatestMembershipPurchaseForPlanQuery(Tenant, Client, plan.Id, Gift: false), CancellationToken.None))!.Id);
        Assert.Equal(gift.Id.Value, (await handler.HandleAsync(new GetLatestMembershipPurchaseForPlanQuery(Tenant, Client, plan.Id, Gift: true), CancellationToken.None))!.Id);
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
            new GetLatestMembershipPurchaseForPlanQuery(Tenant, Client, plan.Id, Gift: false), CancellationToken.None);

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
            new GetLatestMembershipPurchaseForPlanQuery(Tenant, Client, plan.Id, Gift: false), CancellationToken.None);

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
            new GetLatestMembershipPurchaseForPlanQuery(Tenant, Client, plan.Id, Gift: false), CancellationToken.None);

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
            new GetLatestMembershipPurchaseForPlanQuery(TenantId.New(), Client, plan.Id, Gift: false), CancellationToken.None);

        Assert.Null(dto);
    }

    // ── Booking membership gate ─────────────────────────────────────────

    [Fact]
    public async Task CreateBooking_WithValidMembership_Succeeds()
    {
        var bookingRepo = new FakeBookingRepository();
        var validation = new FakeMembershipValidationPort { ShouldThrow = false };
        var dto = await new CreateBookingHandler(bookingRepo, validation).HandleAsync(
            new CreateBookingCommand(Tenant, BkgClientId.New(), BkgSlotId.New(), 10, false, false, DateTimeOffset.UtcNow.AddHours(1), true, MembershipId: Guid.NewGuid()) { Author = BookingAuthor.Person },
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
                new CreateBookingCommand(Tenant, BkgClientId.New(), BkgSlotId.New(), 10, false, false, DateTimeOffset.UtcNow.AddHours(1), true, MembershipId: Guid.NewGuid()) { Author = BookingAuthor.Person },
                CancellationToken.None));
    }

    [Fact]
    public async Task CreateBooking_WithoutMembership_SkipsGate()
    {
        var bookingRepo = new FakeBookingRepository();
        var dto = await new CreateBookingHandler(bookingRepo).HandleAsync(
            new CreateBookingCommand(Tenant, BkgClientId.New(), BkgSlotId.New(), 10, false, false, DateTimeOffset.UtcNow.AddHours(1), true) { Author = BookingAuthor.Person },
            CancellationToken.None);
        Assert.Equal("Confirmed", dto.Status);
    }

    // ── Tenant isolation and plan handlers (AUD-MEMB matrix M26) ────────

    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    [Fact]
    public async Task SuspendMembership_WrongTenant_NotFound_AndTheMembershipStaysActive()
    {
        var repo = new FakeMembershipRepository();
        var m = await ActiveMembershipAsync(repo);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SuspendMembershipHandler(repo).HandleAsync(
                new SuspendMembershipCommand(TenantId.New(), m.Id, "reason"), CancellationToken.None));

        Assert.Equal("membership.not_found", ex.Message);
        Assert.Equal(MembershipStatus.Active, m.Status);
    }

    [Fact]
    public async Task ConsumeVisit_WrongTenant_NotFound_AndTheBalanceIsUntouched()
    {
        var repo = new FakeMembershipRepository();
        var m = await ActiveMembershipAsync(repo, visits: 3);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ConsumeVisitHandler(repo).HandleAsync(
                new ConsumeVisitCommand(TenantId.New(), m.Id, Guid.NewGuid(), Guid.NewGuid(), Today),
                CancellationToken.None));

        Assert.Equal("membership.not_found", ex.Message);
        Assert.Equal(3, m.RemainingVisits);
        Assert.Empty(m.ConsumedVisits);
    }

    [Fact]
    public async Task ConsumeVisit_UnknownMembership_NotFound()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ConsumeVisitHandler(new FakeMembershipRepository()).HandleAsync(
                new ConsumeVisitCommand(Tenant, MembershipId.New(), Guid.NewGuid(), Guid.NewGuid(), Today),
                CancellationToken.None));

        Assert.Equal("membership.not_found", ex.Message);
    }

    [Fact]
    public async Task GetClientMemberships_NeverReturnsAnotherTenantsMembership()
    {
        var repo = new FakeMembershipRepository();
        var mine = await ActiveMembershipAsync(repo);
        var other = TenantId.New();
        await repo.AddAsync(Membership.Create(other, Client, "Elsewhere", 5, Now.AddDays(-1), Now.AddMonths(1)), CancellationToken.None);

        var result = await new GetClientMembershipsQueryHandler(repo).HandleAsync(
            new GetClientMembershipsQuery(Tenant, Client, PageRequest.Of(1, 10), DateOnly.FromDateTime(Now.UtcDateTime)), CancellationToken.None);

        Assert.Equal(mine.Id.Value, Assert.Single(result.Items).Id);
        Assert.Equal(1, result.TotalCount);
    }

    [Fact]
    public async Task GetTenantMembershipsInWindow_NeverReturnsAnotherTenantsMembership()
    {
        var repo = new FakeMembershipRepository();
        var mine = await ActiveMembershipAsync(repo);
        await repo.AddAsync(
            Membership.Create(TenantId.New(), Client, "Elsewhere", 5, Now.AddDays(-1), Now.AddMonths(1)), CancellationToken.None);

        var result = await new GetTenantMembershipsInWindowQueryHandler(repo).HandleAsync(
            new GetTenantMembershipsInWindowQuery(Tenant, Now, Now.AddMonths(2), DateOnly.FromDateTime(Now.UtcDateTime)), CancellationToken.None);

        Assert.Equal(mine.Id.Value, Assert.Single(result).Id);
    }

    // #8314 (D52-M3) — the window read answers the ONE «закінчується» rule for the studio's day and how many visits were taken, so the cell can group and draw them.
    [Fact]
    public async Task GetTenantMembershipsInWindow_FlagsTheExpiringOnes_ByTheSingleRule_AndCountsTheConsumedVisits()
    {
        var repo = new FakeMembershipRepository();
        await repo.AddAsync(Membership.Create(Tenant, Client, "Far", 8, Now.AddDays(-1), Now.AddDays(60)), CancellationToken.None);
        await repo.AddAsync(Membership.Create(Tenant, Client, "OneVisit", 1, Now.AddDays(-1), Now.AddDays(40)), CancellationToken.None);
        await repo.AddAsync(Membership.Create(Tenant, Client, "FewDays", 5, Now.AddDays(-1), Now.AddDays(3)), CancellationToken.None);

        var result = await new GetTenantMembershipsInWindowQueryHandler(repo).HandleAsync(
            new GetTenantMembershipsInWindowQuery(Tenant, Now, Now.AddMonths(3), DateOnly.FromDateTime(Now.UtcDateTime)), CancellationToken.None);

        Assert.Equal(["OneVisit", "FewDays"], result.Where(m => m.IsExpiring == true).Select(m => m.PlanName).OrderByDescending(n => n).ToList());
        Assert.All(result, m => Assert.Equal(0, m.ConsumedVisits));
    }

    // #8655 — expiry is read from ValidUntil, never from Status: nothing stores an Expired status, so a
    // membership past its term reads Active and the query has to say it is not usable.
    [Fact]
    public async Task GetClientMemberships_PastItsTerm_IsFlaggedLapsedAndNotValid_WhileStatusStaysActive()
    {
        var repo = new FakeMembershipRepository();
        var lapsed = Membership.Create(Tenant, Client, "Old", 5, Now.AddMonths(-2), Now.AddDays(-3));
        await repo.AddAsync(lapsed, CancellationToken.None);

        var item = Assert.Single((await new GetClientMembershipsQueryHandler(repo).HandleAsync(
            new GetClientMembershipsQuery(Tenant, Client, PageRequest.Of(1, 10), DateOnly.FromDateTime(Now.UtcDateTime)),
            CancellationToken.None)).Items);

        Assert.Equal("Active", item.Status);
        Assert.False(item.IsValidToday);
        Assert.True(item.HasLapsed);
    }

    [Fact]
    public async Task GetClientMemberships_SuspendedAndPastItsTerm_IsNotValid()
    {
        var repo = new FakeMembershipRepository();
        var lapsed = Membership.Create(Tenant, Client, "Old", 5, Now.AddMonths(-2), Now.AddDays(-3));
        lapsed.Suspend("test");
        await repo.AddAsync(lapsed, CancellationToken.None);

        var item = Assert.Single((await new GetClientMembershipsQueryHandler(repo).HandleAsync(
            new GetClientMembershipsQuery(Tenant, Client, PageRequest.Of(1, 10), DateOnly.FromDateTime(Now.UtcDateTime)),
            CancellationToken.None)).Items);

        Assert.False(item.IsValidToday);
        Assert.True(item.HasLapsed);
    }

    [Fact]
    public async Task GetClientMemberships_ResumedAfterItsTerm_IsActiveByStatusButNotValid()
    {
        var repo = new FakeMembershipRepository();
        var lapsed = Membership.Create(Tenant, Client, "Old", 5, Now.AddMonths(-2), Now.AddDays(-3));
        lapsed.Suspend("test");
        lapsed.Resume(Now);
        await repo.AddAsync(lapsed, CancellationToken.None);

        var item = Assert.Single((await new GetClientMembershipsQueryHandler(repo).HandleAsync(
            new GetClientMembershipsQuery(Tenant, Client, PageRequest.Of(1, 10), DateOnly.FromDateTime(Now.UtcDateTime)),
            CancellationToken.None)).Items);

        Assert.Equal("Active", item.Status);
        Assert.False(item.IsValidToday);
        Assert.True(item.HasLapsed);
    }

    [Fact]
    public async Task GetClientMemberships_InsideItsTerm_IsValidAndNotLapsed()
    {
        var repo = new FakeMembershipRepository();
        await ActiveMembershipAsync(repo);

        var item = Assert.Single((await new GetClientMembershipsQueryHandler(repo).HandleAsync(
            new GetClientMembershipsQuery(Tenant, Client, PageRequest.Of(1, 10), DateOnly.FromDateTime(Now.UtcDateTime)),
            CancellationToken.None)).Items);

        Assert.True(item.IsValidToday);
        Assert.False(item.HasLapsed);
    }

    private static async Task<MembershipPlan> StoredPlanAsync(IMembershipPlanRepository plans, TenantId tenant, string name = "8 занять")
    {
        var plan = MembershipPlan.Create(tenant, name, 8, false, 30, 120_000);
        await plans.AddAsync(plan, CancellationToken.None);
        return plan;
    }

    [Fact]
    public async Task CreateMembershipPlan_ValidInput_ReturnsAnActivePlan()
    {
        var plans = new FakeMembershipPlanRepository();

        var dto = await new CreateMembershipPlanHandler(plans).HandleAsync(
            new CreateMembershipPlanCommand(Tenant, "8 занять", 8, false, 30, 120_000), CancellationToken.None);

        Assert.True(dto.IsActive);
        Assert.Equal(120_000, dto.PriceKopecks);
        Assert.Equal(30, dto.ValidityDays);
        Assert.False(dto.CoversIndividualSessions);
        Assert.Equal(dto.Id, Assert.Single(await plans.GetAllAsync(Tenant, CancellationToken.None)).Id.Value);
    }

    [Fact]
    public async Task CreateMembershipPlan_NonPositivePrice_ThrowsAndStoresNothing()
    {
        var plans = new FakeMembershipPlanRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CreateMembershipPlanHandler(plans).HandleAsync(
                new CreateMembershipPlanCommand(Tenant, "Free", 8, false, 30, 0), CancellationToken.None));

        Assert.Equal("membership.plan_price_invalid", ex.Message);
        Assert.Empty(await plans.GetAllAsync(Tenant, CancellationToken.None));
    }

    [Fact]
    public async Task UpdateMembershipPlan_ExistingPlan_AppliesTheNewTerms()
    {
        var plans = new FakeMembershipPlanRepository();
        var plan = await StoredPlanAsync(plans, Tenant);

        var dto = await new UpdateMembershipPlanHandler(plans).HandleAsync(
            new UpdateMembershipPlanCommand(Tenant, plan.Id, "12 занять", 12, false, 60, 150_000, PlanScope.Group | PlanScope.Individual), CancellationToken.None);

        Assert.Equal("12 занять", dto.Name);
        Assert.Equal(12, dto.VisitCount);
        Assert.Equal(150_000, dto.PriceKopecks);
        Assert.True(dto.CoversIndividualSessions);
    }

    [Fact]
    public async Task UpdateMembershipPlan_PauseAllowanceSet_StoresItAndLeavesTheTermsAlone()
    {
        var plans = new FakeMembershipPlanRepository();
        var plan = await StoredPlanAsync(plans, Tenant);

        var dto = await new UpdateMembershipPlanHandler(plans).HandleAsync(
            new UpdateMembershipPlanCommand(Tenant, plan.Id, "8 занять", 8, false, 60, 120_000, PlanScope.Group, new PlanPauseAllowanceEdit(14)), CancellationToken.None);

        Assert.Equal(14, dto.PauseDaysAllowed);
        Assert.Equal(14, plan.PauseDaysAllowed);
    }

    [Fact]
    public async Task UpdateMembershipPlan_FormThatDoesNotKnowThePause_KeepsTheStoredAllowance()
    {
        var plans = new FakeMembershipPlanRepository();
        var plan = await StoredPlanAsync(plans, Tenant);
        plan.SetPauseAllowance(7, Now);

        await new UpdateMembershipPlanHandler(plans).HandleAsync(
            new UpdateMembershipPlanCommand(Tenant, plan.Id, "8 занять", 8, false, 60, 120_000, PlanScope.Group), CancellationToken.None);

        Assert.Equal(7, plan.PauseDaysAllowed);
    }

    [Fact]
    public async Task UpdateMembershipPlan_PauseAllowanceClearedExplicitly_BecomesNoRule()
    {
        var plans = new FakeMembershipPlanRepository();
        var plan = await StoredPlanAsync(plans, Tenant);
        plan.SetPauseAllowance(7, Now);

        await new UpdateMembershipPlanHandler(plans).HandleAsync(
            new UpdateMembershipPlanCommand(Tenant, plan.Id, "8 занять", 8, false, 60, 120_000, PlanScope.Group, new PlanPauseAllowanceEdit(null)), CancellationToken.None);

        Assert.Null(plan.PauseDaysAllowed);
    }

    [Fact]
    public async Task UpdateMembershipPlan_PauseAllowanceOutOfRange_IsRefused()
    {
        var plans = new FakeMembershipPlanRepository();
        var plan = await StoredPlanAsync(plans, Tenant);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new UpdateMembershipPlanHandler(plans).HandleAsync(
                new UpdateMembershipPlanCommand(Tenant, plan.Id, "8 занять", 8, false, 60, 120_000, PlanScope.Group, new PlanPauseAllowanceEdit(366)), CancellationToken.None));

        Assert.Equal("membership.plan_pause_invalid", ex.Message);
    }

    // D52-X39 (#11551) — the gift offer travels with the create, and an edit that does not draw the group (the flag is off) must not wipe it.
    [Fact]
    public async Task MembershipPlan_GiftOffer_IsCreatedKeptSetAndCleared()
    {
        var plans = new FakeMembershipPlanRepository();
        var created = await new CreateMembershipPlanHandler(plans).HandleAsync(
            new CreateMembershipPlanCommand(Tenant, "8 занять", 8, false, 30, 120_000, GiftValidMonths: 6), CancellationToken.None);
        Assert.Equal(6, created.GiftValidMonths);
        var id = new MembershipPlanId(created.Id);

        Task<MembershipPlanDto> Update(PlanGiftOfferEdit? offer) => new UpdateMembershipPlanHandler(plans).HandleAsync(
            new UpdateMembershipPlanCommand(Tenant, id, "8 занять", 8, false, 30, 130_000, PlanScope.Group, GiftOffer: offer), CancellationToken.None);

        Assert.Equal(6, (await Update(null)).GiftValidMonths);
        Assert.Equal(12, (await Update(new PlanGiftOfferEdit(12))).GiftValidMonths);
        Assert.Null((await Update(new PlanGiftOfferEdit(null))).GiftValidMonths);
    }

    // #10850 — the terms text travels with the create, and an edit that does not draw the field must not wipe it.
    [Fact]
    public async Task MembershipPlan_TermsText_IsCreatedKeptSetAndCleared()
    {
        var plans = new FakeMembershipPlanRepository();
        var created = await new CreateMembershipPlanHandler(plans).HandleAsync(
            new CreateMembershipPlanCommand(Tenant, "8 занять", 8, false, 30, 120_000, TermsText: "  Особистий.  "), CancellationToken.None);
        Assert.Equal("Особистий.", created.TermsText);
        var id = new MembershipPlanId(created.Id);

        Task<MembershipPlanDto> Update(PlanTermsEdit? terms) => new UpdateMembershipPlanHandler(plans).HandleAsync(
            new UpdateMembershipPlanCommand(Tenant, id, "8 занять", 8, false, 30, 130_000, PlanScope.Group, Terms: terms), CancellationToken.None);

        Assert.Equal("Особистий.", (await Update(null)).TermsText);
        Assert.Equal("Пауза до 14 днів.", (await Update(new PlanTermsEdit("Пауза до 14 днів."))).TermsText);
        Assert.Null((await Update(new PlanTermsEdit(" "))).TermsText);
    }

    // D52-X39 (#11551) — the same command opens a gift purchase when it carries the gift's words.
    [Fact]
    public async Task RequestMembershipPurchase_WithAGiftIntent_OpensAGiftPurchase()
    {
        var plans = new FakeMembershipPlanRepository();
        var plan = await StoredPlanAsync(plans, Tenant);
        plan.SetGiftOffer(6, Now);
        var purchases = new FakeMembershipPurchaseRepository();
        var buyer = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New();

        var dto = await new RequestMembershipPurchaseHandler(plans, purchases).HandleAsync(
            new RequestMembershipPurchaseCommand(Tenant, Client, plan.Id, new MembershipGiftIntent(buyer, "Марія", "Вітаю")), CancellationToken.None);

        var stored = await purchases.FindAsync(new MembershipPurchaseId(dto.Id), Tenant, CancellationToken.None);
        Assert.True(stored!.IsGift);
        Assert.Equal(buyer, stored.GiftBuyer);
        Assert.Equal("Вітаю", stored.GiftWish);
    }

    [Fact]
    public async Task UpdateMembershipPlan_UnknownPlan_NotFound()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new UpdateMembershipPlanHandler(new FakeMembershipPlanRepository()).HandleAsync(
                new UpdateMembershipPlanCommand(Tenant, MembershipPlanId.New(), "Plan", 8, false, 30, 100, PlanScope.Group),
                CancellationToken.None));

        Assert.Equal("membership.plan_not_found", ex.Message);
    }

    [Fact]
    public async Task UpdateMembershipPlan_WrongTenant_NotFound_AndThePlanIsUntouched()
    {
        var plans = new FakeMembershipPlanRepository();
        var plan = await StoredPlanAsync(plans, Tenant);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new UpdateMembershipPlanHandler(plans).HandleAsync(
                new UpdateMembershipPlanCommand(TenantId.New(), plan.Id, "Hijacked", 99, false, 30, 1, PlanScope.Group),
                CancellationToken.None));

        Assert.Equal("membership.plan_not_found", ex.Message);
        Assert.Equal("8 занять", plan.Name);
        Assert.Equal(120_000, plan.PriceKopecks);
    }

    [Fact]
    public async Task SetMembershipPlanActive_TogglesTheFlagBothWays()
    {
        var plans = new FakeMembershipPlanRepository();
        var plan = await StoredPlanAsync(plans, Tenant);
        var handler = new SetMembershipPlanActiveHandler(plans);

        var withdrawn = await handler.HandleAsync(new SetMembershipPlanActiveCommand(Tenant, plan.Id, false), CancellationToken.None);
        var restored = await handler.HandleAsync(new SetMembershipPlanActiveCommand(Tenant, plan.Id, true), CancellationToken.None);

        Assert.False(withdrawn.IsActive);
        Assert.True(restored.IsActive);
    }

    [Fact]
    public async Task SetMembershipPlanActive_UnknownPlan_NotFound()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SetMembershipPlanActiveHandler(new FakeMembershipPlanRepository()).HandleAsync(
                new SetMembershipPlanActiveCommand(Tenant, MembershipPlanId.New(), false), CancellationToken.None));

        Assert.Equal("membership.plan_not_found", ex.Message);
    }

    [Fact]
    public async Task SetMembershipPlanActive_WrongTenant_NotFound_AndThePlanStaysOnSale()
    {
        var plans = new FakeMembershipPlanRepository();
        var plan = await StoredPlanAsync(plans, Tenant);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SetMembershipPlanActiveHandler(plans).HandleAsync(
                new SetMembershipPlanActiveCommand(TenantId.New(), plan.Id, false), CancellationToken.None));

        Assert.Equal("membership.plan_not_found", ex.Message);
        Assert.True(plan.IsActive);
    }

    [Fact]
    public async Task GetMembershipPlans_ReturnsOnlyTheCallersTenant_ActiveOnlyOrAll()
    {
        var plans = new FakeMembershipPlanRepository();
        var onSale = await StoredPlanAsync(plans, Tenant, "On sale");
        var withdrawn = await StoredPlanAsync(plans, Tenant, "Withdrawn");
        withdrawn.Deactivate();
        await StoredPlanAsync(plans, TenantId.New(), "Elsewhere");
        var handler = new GetMembershipPlansHandler(plans);

        var storefront = await handler.HandleAsync(new GetMembershipPlansQuery(Tenant), CancellationToken.None);
        var admin = await handler.HandleAsync(new GetMembershipPlansQuery(Tenant, ActiveOnly: false), CancellationToken.None);

        Assert.Equal(onSale.Id.Value, Assert.Single(storefront).Id);
        Assert.Equal(
            new[] { onSale.Id.Value, withdrawn.Id.Value }.Order(),
            admin.Select(p => p.Id).Order());
    }
}

// #7486 / DEC-277 item 5 — the host's merge of two clients moves every membership and every purchase of the retired client onto the survivor.
public sealed class MoveMembershipsOnClientsMergedHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
    private readonly MembershipClientId _survivor = new(Guid.NewGuid());
    private readonly MembershipClientId _retired = new(Guid.NewGuid());

    private static Membership MembershipOf(MembershipClientId client) =>
        Membership.Create(Tenant, client, "10 visits", 10, Now, Now.AddDays(60), isUnlimited: false, purchasedAt: Now);

    private static MembershipPurchase PurchaseOf(MembershipClientId client) =>
        MembershipPurchase.Request(MembershipPlan.Create(Tenant, "Unlimited", 0, isUnlimited: true, validityDays: 30, priceKopecks: 180000), client, Now);

    [Fact]
    public async Task EveryMembershipAndPurchaseOfTheRetiredClient_MovesToTheSurvivor()
    {
        var memberships = new FakeMembershipRepository();
        var purchases = new FakeMembershipPurchaseRepository();
        var held = MembershipOf(_retired);
        var bystander = MembershipOf(new MembershipClientId(Guid.NewGuid()));
        var purchase = PurchaseOf(_retired);
        await memberships.AddAsync(held, CancellationToken.None);
        await memberships.AddAsync(bystander, CancellationToken.None);
        await purchases.AddAsync(purchase, CancellationToken.None);

        var result = await new MoveMembershipsOnClientsMergedHandler(memberships, purchases, new FixedClock(Now))
            .HandleAsync(new MoveMembershipsOnClientsMergedCommand(Tenant, _survivor, _retired), CancellationToken.None);

        Assert.Equal(new MoveMembershipsOnClientsMergedResult(1, 1), result);
        Assert.Equal(_survivor, held.ClientId);
        Assert.Equal(_survivor, purchase.ClientId);
        Assert.NotEqual(_survivor, bystander.ClientId);
        Assert.Equal(_retired, Assert.Single(held.DomainEvents.OfType<MembershipMovedOnClientMerge>()).RetiredClientId);
    }

    [Fact]
    public async Task AMembershipKeepsItsVisitsAndValidity_OnlyTheOwnerChanges()
    {
        var memberships = new FakeMembershipRepository();
        var held = MembershipOf(_retired);
        var validUntilBefore = held.ValidUntil;
        await memberships.AddAsync(held, CancellationToken.None);

        await new MoveMembershipsOnClientsMergedHandler(memberships, new FakeMembershipPurchaseRepository(), new FixedClock(Now))
            .HandleAsync(new MoveMembershipsOnClientsMergedCommand(Tenant, _survivor, _retired), CancellationToken.None);

        Assert.Equal(10, held.RemainingVisits);
        Assert.Equal(validUntilBefore, held.ValidUntil);
    }

    [Fact]
    public async Task ARerunFindsNothingLeft_AndAnotherSpaceIsNotTouched()
    {
        var memberships = new FakeMembershipRepository();
        var purchases = new FakeMembershipPurchaseRepository();
        await memberships.AddAsync(MembershipOf(_retired), CancellationToken.None);
        var handler = new MoveMembershipsOnClientsMergedHandler(memberships, purchases, new FixedClock(Now));

        await handler.HandleAsync(new MoveMembershipsOnClientsMergedCommand(Tenant, _survivor, _retired), CancellationToken.None);
        var again = await handler.HandleAsync(new MoveMembershipsOnClientsMergedCommand(Tenant, _survivor, _retired), CancellationToken.None);
        var elsewhere = await handler.HandleAsync(new MoveMembershipsOnClientsMergedCommand(TenantId.New(), _survivor, _survivor), CancellationToken.None);

        Assert.Equal(new MoveMembershipsOnClientsMergedResult(0, 0), again);
        Assert.Equal(new MoveMembershipsOnClientsMergedResult(0, 0), elsewhere);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

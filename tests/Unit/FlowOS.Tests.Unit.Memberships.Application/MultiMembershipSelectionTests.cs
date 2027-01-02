using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Application;

// #3744 — which membership a visit is drawn from when a client holds several.
//
// The (TenantId, ClientId) index is not unique, so this is reachable in production today and had ZERO test
// coverage: nothing anywhere exercised the selection with more than one candidate. The rule is the
// 2026-07-20 owner ruling (expires soonest) plus the #3744 tie-break (earliest purchased).
//
// The fake returns rows in INSERTION order, on purpose. Every test below inserts the candidates in the
// order that would produce the WRONG answer if the ordering were dropped — so a test failing to order
// cannot pass by accident, which is the trap that let the tie-break gap exist unnoticed.
file sealed class OrderedFakeMembershipRepository : IMembershipRepository
{
    private readonly List<Membership> _store = [];

    public void Seed(Membership m) => _store.Add(m);

    public Task<Membership?> FindByDrawnAttendanceAsync(TenantId tenantId, Guid attendanceId, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<IReadOnlyList<Guid>> GetDrawnAttendanceIdsAsync(TenantId tenantId, IReadOnlyCollection<Guid> attendanceIds, CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<Membership?> FindAsync(MembershipId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(m => m.Id == id && m.TenantId == tenantId));
    public Task<IReadOnlyList<Membership>> GetSharedAcrossTenantsAsync(IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Membership>>([]);
    public void TouchForConcurrency(Membership membership) { }
    public Task<IReadOnlyList<Membership>> GetSharedWithClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Membership>>(_store.Where(m => m.TenantId == tenantId && m.Members.Any(x => x.ClientId == clientId)).ToList());
    public Task<IReadOnlyList<Membership>> GetByClientAsync(TenantId tenantId, MembershipClientId clientId, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Membership>>(
            _store.Where(m => m.TenantId == tenantId && m.ClientId == clientId).Skip(skip).Take(take).ToList());
    public Task<IReadOnlyList<Membership>> GetExpiringInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Membership>>([]);
    public Task<IReadOnlyList<Membership>> GetExpiringCandidatesAsync(TenantId tenantId, DateTimeOffset notBefore, DateTimeOffset endsOnOrBefore, int maxRemainingVisits, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Membership>>(_store.Where(m => m.TenantId == tenantId).ToList());
    public Task<IReadOnlyDictionary<Guid, int>> CountActiveBySourcePlanAsync(TenantId tenantId, DateTimeOffset notBefore, CancellationToken ct) => Task.FromResult<IReadOnlyDictionary<Guid, int>>(new Dictionary<Guid, int>());
    public Task<int> CountByClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken ct)
        => Task.FromResult(_store.Count(m => m.TenantId == tenantId && m.ClientId == clientId));
    public Task<IReadOnlyList<Membership>> GetByClientsAsync(TenantId tenantId, IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Membership>>(_store.Where(m => m.TenantId == tenantId && clientIds.Contains(m.ClientId)).ToList());
    public Task<IReadOnlyList<Membership>> GetByClientsAcrossTenantsAsync(IReadOnlyCollection<MembershipClientId> clientIds, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Membership>>(_store.Where(m => clientIds.Contains(m.ClientId)).ToList());
    public Task AddAsync(Membership m, CancellationToken ct) { _store.Add(m); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class MultiMembershipSelectionTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly MembershipClientId Client = MembershipClientId.New();
    private static readonly DateOnly Today = new(2026, 8, 10);
    private static readonly DateTimeOffset From = new(new DateTime(2026, 8, 1), TimeSpan.Zero);

    private static Membership Held(string name, DateOnly expiresOn, DateTimeOffset purchasedAt, int visits = 5) =>
        Membership.Create(
            Tenant, Client, name, visits, From,
            new DateTimeOffset(expiresOn.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            isUnlimited: false,
            purchasedAt: purchasedAt);

    private static IMembershipRepository Repo(params Membership[] held)
    {
        var repo = new OrderedFakeMembershipRepository();
        foreach (var m in held)
            repo.Seed(m);
        return repo;
    }

    private static async Task<MembershipDto?> SelectAsync(params Membership[] held)
    {
        var handler = new GetUsableMembershipQueryHandler(new GetUsableMembershipsQueryHandler(Repo(held)));
        return await handler.HandleAsync(new GetUsableMembershipQuery(Tenant, Client, Today, SlotAreas: PlanScope.Group), CancellationToken.None);
    }

    private static async Task<IReadOnlyList<MembershipDto>> SelectAllAsync(params Membership[] held)
    {
        var handler = new GetUsableMembershipsQueryHandler(Repo(held));
        return await handler.HandleAsync(new GetUsableMembershipsQuery(Tenant, Client, Today, SlotAreas: PlanScope.Group), CancellationToken.None);
    }

    // ── Batch read for a page of clients (#7058) ─────────────────────────

    private static Membership HeldFor(TenantId tenant, MembershipClientId client, string name, DateOnly expiresOn) =>
        Membership.Create(
            tenant, client, name, 5, From,
            new DateTimeOffset(expiresOn.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            isUnlimited: false,
            purchasedAt: From);

    [Fact]
    public async Task ForClients_ReturnsTheSoonestUsableMembershipPerClient_AndOmitsClientsWithNone()
    {
        var other = MembershipClientId.New();
        var none = MembershipClientId.New();
        var repo = new OrderedFakeMembershipRepository();
        repo.Seed(HeldFor(Tenant, Client, "Longer", new DateOnly(2026, 12, 31)));
        repo.Seed(HeldFor(Tenant, Client, "Sooner", new DateOnly(2026, 8, 20)));
        repo.Seed(HeldFor(Tenant, Client, "Expired", new DateOnly(2026, 8, 1)));
        repo.Seed(HeldFor(Tenant, other, "Other plan", new DateOnly(2026, 9, 1)));

        var result = await new GetUsableMembershipsForClientsQueryHandler(repo).HandleAsync(
            new GetUsableMembershipsForClientsQuery(Tenant, [Client, other, none], Today), CancellationToken.None);

        Assert.Equal("Sooner", result[Client.Value].PlanName);
        Assert.Equal("Other plan", result[other.Value].PlanName);
        Assert.False(result.ContainsKey(none.Value));
    }

    [Fact]
    public async Task ForClients_NeverReturnsAnotherTenantsMembership()
    {
        var repo = new OrderedFakeMembershipRepository();
        repo.Seed(HeldFor(TenantId.New(), Client, "Other studio", new DateOnly(2026, 9, 1)));

        var result = await new GetUsableMembershipsForClientsQueryHandler(repo).HandleAsync(
            new GetUsableMembershipsForClientsQuery(Tenant, [Client], Today), CancellationToken.None);

        Assert.Empty(result);
    }

    // ── The plural query is the primitive (#3802) ────────────────────────
    //
    // The CRM card lists all usable memberships and marks the one a booking draws. If that list and the
    // singular answer were computed separately they could name different memberships — which IS the #3802
    // defect. These tests pin that they cannot.

    [Fact]
    public async Task All_ReturnsEveryUsableMembership_InConsumptionOrder()
    {
        var all = await SelectAllAsync(
            Held("Longer", new DateOnly(2026, 12, 31), From),
            Held("Sooner", new DateOnly(2026, 8, 20), From),
            Held("Middle", new DateOnly(2026, 9, 15), From));

        Assert.Equal(["Sooner", "Middle", "Longer"], all.Select(m => m.PlanName));
    }

    [Fact]
    public async Task All_ExcludesMembershipsThatAreNotUsableToday()
    {
        var suspended = Held("Suspended", new DateOnly(2026, 8, 12), From);
        suspended.Suspend("owner_request");

        var all = await SelectAllAsync(
            Held("Expired", new DateOnly(2026, 8, 1), From),
            suspended,
            Held("Live", new DateOnly(2026, 9, 1), From));

        Assert.Equal(["Live"], all.Select(m => m.PlanName));
    }

    [Fact]
    public async Task All_AppliesTheSameSameDayTieBreakAsTheSingular()
    {
        var expiry = new DateOnly(2026, 8, 20);

        var all = await SelectAllAsync(
            Held("BoughtLater", expiry, new DateTimeOffset(new DateTime(2026, 8, 5), TimeSpan.Zero)),
            Held("BoughtFirst", expiry, new DateTimeOffset(new DateTime(2026, 7, 1), TimeSpan.Zero)));

        Assert.Equal(["BoughtFirst", "BoughtLater"], all.Select(m => m.PlanName));
    }

    // The head of the list and the singular answer must be the same membership, always. This is the
    // assertion the CRM card's correctness rests on.
    [Fact]
    public async Task Singular_IsTheHeadOfThePluralList()
    {
        var held = new[]
        {
            Held("Longer", new DateOnly(2026, 12, 31), From),
            Held("Sooner", new DateOnly(2026, 8, 20), From),
        };

        var all = await SelectAllAsync(held);
        var one = await SelectAsync(held);

        Assert.NotNull(one);
        Assert.Equal(all[0].Id, one.Id);
    }

    [Fact]
    public async Task All_ReturnsEmpty_WhenNothingIsUsable()
    {
        Assert.Empty(await SelectAllAsync(Held("Expired", new DateOnly(2026, 8, 1), From)));
        Assert.Empty(await SelectAllAsync());
    }

    // ── The 2026-07-20 ruling: expires soonest ───────────────────────────

    [Fact]
    public async Task TwoActiveMemberships_DrawsFromTheOneExpiringSooner()
    {
        var result = await SelectAsync(
            Held("Longer", new DateOnly(2026, 12, 31), From),
            Held("Sooner", new DateOnly(2026, 8, 20), From));

        Assert.NotNull(result);
        Assert.Equal("Sooner", result.PlanName);
    }

    // Same fixture, opposite insertion order — the answer must not move. Without this the test above
    // passes just as well when the ordering is deleted, because the fake happened to yield the right row
    // first.
    [Fact]
    public async Task TwoActiveMemberships_SelectionDoesNotDependOnInsertionOrder()
    {
        var result = await SelectAsync(
            Held("Sooner", new DateOnly(2026, 8, 20), From),
            Held("Longer", new DateOnly(2026, 12, 31), From));

        Assert.NotNull(result);
        Assert.Equal("Sooner", result.PlanName);
    }

    // ── The #3744 tie-break: same expiry DAY, earliest purchased ─────────

    [Fact]
    public async Task SameExpiryDay_DrawsFromTheEarliestPurchased()
    {
        var expiry = new DateOnly(2026, 8, 20);

        var result = await SelectAsync(
            Held("BoughtLater", expiry, new DateTimeOffset(new DateTime(2026, 8, 5), TimeSpan.Zero)),
            Held("BoughtFirst", expiry, new DateTimeOffset(new DateTime(2026, 7, 1), TimeSpan.Zero)));

        Assert.NotNull(result);
        Assert.Equal("BoughtFirst", result.PlanName);
    }

    [Fact]
    public async Task SameExpiryDay_TieBreakDoesNotDependOnInsertionOrder()
    {
        var expiry = new DateOnly(2026, 8, 20);

        var result = await SelectAsync(
            Held("BoughtFirst", expiry, new DateTimeOffset(new DateTime(2026, 7, 1), TimeSpan.Zero)),
            Held("BoughtLater", expiry, new DateTimeOffset(new DateTime(2026, 8, 5), TimeSpan.Zero)));

        Assert.NotNull(result);
        Assert.Equal("BoughtFirst", result.PlanName);
    }

    // Expiry outranks purchase time — the tie-break must not become the primary sort.
    [Fact]
    public async Task ExpiryOutranksPurchaseTime()
    {
        var result = await SelectAsync(
            Held("BoughtFirstExpiresLater", new DateOnly(2026, 12, 31), new DateTimeOffset(new DateTime(2026, 1, 1), TimeSpan.Zero)),
            Held("BoughtLastExpiresSooner", new DateOnly(2026, 8, 20), new DateTimeOffset(new DateTime(2026, 8, 9), TimeSpan.Zero)));

        Assert.NotNull(result);
        Assert.Equal("BoughtLastExpiresSooner", result.PlanName);
    }

    // ── What must NOT be selected ────────────────────────────────────────

    // An unlimited membership holds RemainingVisits = 0 by construction, so the naive "has visits left"
    // predicate drops it and the person who paid for one books as though they had nothing (#3096). Asserted
    // here because that predicate is exactly what a future refactor of this selection would reach for.
    [Fact]
    public async Task UnlimitedMembership_IsSelectableDespiteZeroRemainingVisits()
    {
        var unlimited = Membership.Create(
            Tenant, Client, "Unlimited", 0, From,
            new DateTimeOffset(new DateTime(2026, 8, 20), TimeSpan.Zero),
            isUnlimited: true, purchasedAt: From);

        var result = await SelectAsync(unlimited);

        Assert.NotNull(result);
        Assert.Equal("Unlimited", result.PlanName);
        Assert.Equal(0, result.RemainingVisits);
    }

    [Fact]
    public async Task MembershipExpiredBeforeToday_IsNotSelected()
    {
        var result = await SelectAsync(
            Held("Expired", new DateOnly(2026, 8, 1), From),
            Held("Live", new DateOnly(2026, 9, 1), From));

        Assert.NotNull(result);
        Assert.Equal("Live", result.PlanName);
    }

    [Fact]
    public async Task SuspendedMembership_IsNotSelectedEvenWhenItExpiresSoonest()
    {
        var suspended = Held("Suspended", new DateOnly(2026, 8, 12), From);
        suspended.Suspend("owner_request");

        var result = await SelectAsync(suspended, Held("Live", new DateOnly(2026, 9, 1), From));

        Assert.NotNull(result);
        Assert.Equal("Live", result.PlanName);
    }

    [Fact]
    public async Task ExhaustedMembership_IsNotSelectedEvenWhenItExpiresSoonest()
    {
        var exhausted = Held("Exhausted", new DateOnly(2026, 8, 12), From, visits: 1);
        exhausted.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, DateTimeOffset.UtcNow);

        var result = await SelectAsync(exhausted, Held("Live", new DateOnly(2026, 9, 1), From));

        Assert.NotNull(result);
        Assert.Equal("Live", result.PlanName);
    }

    // "Nothing to draw on" is an ANSWER (pay-per-class), not a failure — and a caller must not be able to
    // tell "has none" from "has one that is not usable".
    [Fact]
    public async Task NoUsableMembership_ReturnsNull()
    {
        Assert.Null(await SelectAsync(Held("Expired", new DateOnly(2026, 8, 1), From)));
        Assert.Null(await SelectAsync());
    }

    // Another client's membership is never a candidate, even when it expires sooner.
    [Fact]
    public async Task AnotherClientsMembership_IsNotSelected()
    {
        var other = Membership.Create(
            Tenant, MembershipClientId.New(), "Other", 5, From,
            new DateTimeOffset(new DateTime(2026, 8, 12), TimeSpan.Zero), purchasedAt: From);

        var result = await SelectAsync(other, Held("Mine", new DateOnly(2026, 9, 1), From));

        Assert.NotNull(result);
        Assert.Equal("Mine", result.PlanName);
    }

    // ── #6812 individual sessions ────────────────────────────────────────
    //
    // The non-covering one is inserted FIRST and expires FIRST, so it would win on both the ordering and
    // the insertion order if the coverage filter were dropped — a test that cannot pass by accident.

    private static Membership HeldCovering(string name, DateOnly expiresOn, DateTimeOffset purchasedAt, bool covers) =>
        Membership.Create(
            Tenant, Client, name, 5, From,
            new DateTimeOffset(expiresOn.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            isUnlimited: false,
            purchasedAt: purchasedAt,
            scope: covers ? PlanScope.Group | PlanScope.Individual : PlanScope.Group);

    [Fact]
    public async Task ForAnIndividualSession_ANonCoveringMembershipIsSkipped_EvenWhenItExpiresSooner()
    {
        var groupOnly = HeldCovering("Group only", new DateOnly(2026, 8, 20), From, covers: false);
        var covering = HeldCovering("Covers one-to-one", new DateOnly(2026, 9, 30), From, covers: true);

        var handler = new GetUsableMembershipQueryHandler(new GetUsableMembershipsQueryHandler(Repo(groupOnly, covering)));
        var result = await handler.HandleAsync(
            new GetUsableMembershipQuery(Tenant, Client, Today, SlotAreas: PlanScope.Individual), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("Covers one-to-one", result.PlanName);
    }

    [Fact]
    public async Task ForAnIndividualSession_WithNoCoveringMembership_AnswersNull_ThePayPerSessionAnswer()
    {
        var groupOnly = HeldCovering("Group only", new DateOnly(2026, 8, 20), From, covers: false);

        var handler = new GetUsableMembershipQueryHandler(new GetUsableMembershipsQueryHandler(Repo(groupOnly)));
        var result = await handler.HandleAsync(
            new GetUsableMembershipQuery(Tenant, Client, Today, SlotAreas: PlanScope.Individual), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task ForAGroupSession_CoverageOfIndividualSessionsDoesNotChangeTheChoice()
    {
        var groupOnly = HeldCovering("Group only", new DateOnly(2026, 8, 20), From, covers: false);
        var covering = HeldCovering("Covers one-to-one", new DateOnly(2026, 9, 30), From, covers: true);

        var result = await SelectAsync(groupOnly, covering);

        Assert.NotNull(result);
        Assert.Equal("Group only", result.PlanName);
    }
}

using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #7340 / DEC-221 item 3 — the limit a plan puts on a countable thing. The Pro side is NOT re-derived here: the query
// asks the real ProEntitlementQuery over a real Subscription, so a trial, a cancelled and a lapsed subscription are
// decided by Subscription.GrantsPro exactly as the gate on the same screen decides them. The clock is pinned: the
// "lapsed" case is a trial that ended before it, and must not depend on the day the suite runs (#4591).
public sealed class PlanQuotaQueryTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

    private static PlanQuotaQuery Query(Subscription? subscription, PlanQuotaOptions? options = null) =>
        new(
            new ProEntitlementQuery(new SingleSubscriptionRepository(subscription), new FixedClock(Now)),
            Options.Create(options ?? new PlanQuotaOptions()));

    // The free/core product is the absence of a subscription row (#3178): the base limits apply.
    [Fact]
    public async Task ASubjectWithNoSubscription_GetsTheBaseLimit_ForEveryKind_StudioAndPractitioner()
    {
        var query = Query(null);

        Assert.Equal(1, await query.LimitAsync(TenantId.New(), QuotaKind.RentableHalls, CancellationToken.None));
        Assert.Equal(1, await query.LimitAsync(TenantId.New(), QuotaKind.OnlineClassesPerWeek, CancellationToken.None));
        Assert.Equal(1, await query.LimitAsync(PlatformActorId.New(), QuotaKind.RentableHalls, CancellationToken.None));
        Assert.Equal(1, await query.LimitAsync(PlatformActorId.New(), QuotaKind.OnlineClassesPerWeek, CancellationToken.None));
    }

    // D52-X66 (#12216) — Pro lifts limits instead of blocking features: 20 online payments a month, 3 shop products, 1 widget site.
    [Theory]
    [InlineData(QuotaKind.OnlinePaymentsPerMonth, 20)]
    [InlineData(QuotaKind.ShopProducts, 3)]
    [InlineData(QuotaKind.WidgetSites, 1)]
    public async Task TheD52X66Kinds_HaveTheirRatifiedBaseLimit_ForAStudioAndAPractitioner(QuotaKind kind, int expected)
    {
        var query = Query(null);

        Assert.Equal(expected, await query.LimitAsync(TenantId.New(), kind, CancellationToken.None));
        Assert.Equal(expected, await query.LimitAsync(PlatformActorId.New(), kind, CancellationToken.None));
        Assert.Equal(expected, query.NewStudioLimit(kind));
    }

    [Fact]
    public async Task TheD52X66Kinds_AreLiftedByPro()
    {
        var tenant = TenantId.New();
        var trial = Subscription.StartTrial(
            SubscriptionSubject.Studio(tenant), SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));

        var query = Query(trial);

        Assert.Null(await query.LimitAsync(tenant, QuotaKind.OnlinePaymentsPerMonth, CancellationToken.None));
        Assert.Null(await query.LimitAsync(tenant, QuotaKind.ShopProducts, CancellationToken.None));
        Assert.Null(await query.LimitAsync(tenant, QuotaKind.WidgetSites, CancellationToken.None));
    }

    // QuotaKind is append-only (AGENTS.md): a value inserted before these would renumber them.
    [Fact]
    public void TheQuotaKinds_KeepTheirNumbers()
    {
        Assert.Equal(
            [(QuotaKind.RentableHalls, 0), (QuotaKind.OnlineClassesPerWeek, 1), (QuotaKind.OnlinePaymentsPerMonth, 2), (QuotaKind.ShopProducts, 3), (QuotaKind.WidgetSites, 4)],
            Enum.GetValues<QuotaKind>().Select(k => (k, (int)k)));
    }

    // A subscription that grants Pro lifts the limit entirely: null, not a big number.
    [Fact]
    public async Task AStudioThatHasPro_HasNoLimit()
    {
        var tenant = TenantId.New();
        var trial = Subscription.StartTrial(
            SubscriptionSubject.Studio(tenant), SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));

        var query = Query(trial);

        Assert.Null(await query.LimitAsync(tenant, QuotaKind.RentableHalls, CancellationToken.None));
        Assert.Null(await query.LimitAsync(tenant, QuotaKind.OnlineClassesPerWeek, CancellationToken.None));
    }

    [Fact]
    public async Task APractitionerThatHasPro_HasNoLimit()
    {
        var actor = PlatformActorId.New();
        var trial = Subscription.StartTrial(
            SubscriptionSubject.Practitioner(actor), SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));

        Assert.Null(await Query(trial).LimitAsync(actor, QuotaKind.OnlineClassesPerWeek, CancellationToken.None));
    }

    // Plan-agnostic like IsProAsync (DEC-093): the cheapest paid plan lifts it too.
    [Fact]
    public async Task EveryPaidPlanLiftsTheLimit()
    {
        var tenant = TenantId.New();
        var starter = Subscription.StartTrial(
            SubscriptionSubject.Studio(tenant), SubscriptionPlan.Starter, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));

        Assert.Null(await Query(starter).LimitAsync(tenant, QuotaKind.RentableHalls, CancellationToken.None));
    }

    [Fact]
    public async Task ACancelledSubscription_NoLongerLiftsTheLimit()
    {
        var tenant = TenantId.New();
        var cancelled = Subscription.StartTrial(
            SubscriptionSubject.Studio(tenant), SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));
        cancelled.Cancel(Now.AddHours(-1));

        Assert.Equal(1, await Query(cancelled).LimitAsync(tenant, QuotaKind.RentableHalls, CancellationToken.None));
    }

    // A trial that ended before "now" with no card behind it grants nothing: the limit is back. (The control for
    // the live-trial test above — both use the same pinned clock, so the only difference is the trial window.)
    [Fact]
    public async Task ALapsedTrial_NoLongerLiftsTheLimit()
    {
        var tenant = TenantId.New();
        var lapsed = Subscription.StartTrial(
            SubscriptionSubject.Studio(tenant), SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-60), TimeSpan.FromDays(14));

        Assert.Equal(1, await Query(lapsed).LimitAsync(tenant, QuotaKind.OnlineClassesPerWeek, CancellationToken.None));
    }

    [Fact]
    public async Task TheBaseLimitsComeFromConfiguration_NotFromTheHandler()
    {
        var query = Query(null, new PlanQuotaOptions { FreeRentableHalls = 3, FreeOnlineClassesPerWeek = 7 });

        Assert.Equal(3, await query.LimitAsync(TenantId.New(), QuotaKind.RentableHalls, CancellationToken.None));
        Assert.Equal(7, await query.LimitAsync(TenantId.New(), QuotaKind.OnlineClassesPerWeek, CancellationToken.None));
    }

    // 0 is a legitimate limit (the thing is not available to a free subject); a NEGATIVE number is a typo and reads
    // as 0 — never as "unlimited", which only Pro gets.
    [Fact]
    public async Task AZeroLimitIsKept_AndANegativeOneFailsClosedToZero()
    {
        var zero = Query(null, new PlanQuotaOptions { FreeRentableHalls = 0 });
        var negative = Query(null, new PlanQuotaOptions { FreeRentableHalls = -5 });

        Assert.Equal(0, await zero.LimitAsync(TenantId.New(), QuotaKind.RentableHalls, CancellationToken.None));
        Assert.Equal(0, await negative.LimitAsync(TenantId.New(), QuotaKind.RentableHalls, CancellationToken.None));
    }

    [Fact]
    public async Task AnUnknownKind_IsRefused_NotAnsweredWithSomeLimit()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Query(null).LimitAsync(TenantId.New(), (QuotaKind)99, CancellationToken.None));

        Assert.Equal("platform.quota_kind_unknown", ex.Message);
    }

    // The ratified defaults hold with no configuration at all, and the real section name binds: a key renamed in
    // appsettings.json without the options class would silently fall back to the defaults, so the section is bound
    // here by its constant, with the two keys by name.
    [Fact]
    public void TheDefaultsAreOneHallAndOneOnlineClassAWeek_AndTheSectionBindsByItsName()
    {
        var empty = Options.Create(new PlanQuotaOptions());
        Assert.Equal(1, empty.Value.FreeRentableHalls);
        Assert.Equal(1, empty.Value.FreeOnlineClassesPerWeek);

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"{PlanQuotaOptions.SectionName}:FreeRentableHalls"] = "4",
            [$"{PlanQuotaOptions.SectionName}:FreeOnlineClassesPerWeek"] = "6",
            [$"{PlanQuotaOptions.SectionName}:FreeOnlinePaymentsPerMonth"] = "25",
            [$"{PlanQuotaOptions.SectionName}:FreeShopProducts"] = "5",
            [$"{PlanQuotaOptions.SectionName}:FreeWidgetSites"] = "2",
        }).Build();

        using var provider = new ServiceCollection()
            .Configure<PlanQuotaOptions>(configuration.GetSection(PlanQuotaOptions.SectionName))
            .BuildServiceProvider();

        var bound = provider.GetRequiredService<IOptions<PlanQuotaOptions>>().Value;
        Assert.Equal(4, bound.FreeRentableHalls);
        Assert.Equal(6, bound.FreeOnlineClassesPerWeek);
        Assert.Equal((25, 5, 2), (bound.FreeOnlinePaymentsPerMonth, bound.FreeShopProducts, bound.FreeWidgetSites));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class SingleSubscriptionRepository(Subscription? subscription) : ISubscriptionRepository
    {
        public Task<Subscription?> FindBySubjectAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
            => Task.FromResult(subscription);
        public Task<IReadOnlyList<Subscription>> FindDueForChargeAsync(DateTimeOffset now, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Subscription>>([]);
        public Task<IReadOnlyList<Subscription>> FindStuckInFlightAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Subscription>>([]);
        public Task<IReadOnlyList<Subscription>> FindTrialsToExpireAsync(DateTimeOffset now, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Subscription>>([]);
        public Task<IReadOnlyList<Subscription>> FindDueForCancellationAsync(DateTimeOffset now, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Subscription>>([]);
        public Task<IReadOnlyList<Subscription>> ListAllAsync(int limit, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Subscription>>(subscription is null ? [] : [subscription]);
        public Task<IReadOnlyDictionary<SubscriptionStatus, int>> CountByStatusAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyDictionary<SubscriptionStatus, int>>(new Dictionary<SubscriptionStatus, int>());
        public Task<IReadOnlyList<Subscription>> FindWithCheckoutVisitorOfAsync(PlatformActorId buyer, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<Subscription>>([]);

        public Task AddAsync(Subscription subscription, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task RecordAcquirerReferenceIfStillInFlightAsync(
            SubscriptionSubject subject, string orderId, string acquirerReference, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }
}

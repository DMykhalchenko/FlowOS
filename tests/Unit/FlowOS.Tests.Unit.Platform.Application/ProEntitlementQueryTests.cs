using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class ProEntitlementQueryTests
{
    // No subscription for the subject → NOT Pro (the free/core product is the absence of a row, #3178).
    [Fact]
    public async Task A_Subject_With_No_Subscription_Is_Not_Pro()
    {
        var query = new ProEntitlementQuery(new FakeSubscriptionRepository(null));

        Assert.False(await query.IsProAsync(TenantId.New(), CancellationToken.None));
        Assert.False(await query.IsProAsync(PlatformActorId.New(), CancellationToken.None));
    }

    // A subject whose subscription GrantsPro → Pro. Resolves for a studio and a practitioner alike.
    [Fact]
    public async Task A_Subject_With_A_Granting_Subscription_Is_Pro()
    {
        var tenant = TenantId.New();
        var active = Subscription.StartTrial(SubscriptionSubject.Studio(tenant), SubscriptionPlan.Pro, BillingPeriod.Month, DateTimeOffset.UtcNow, TimeSpan.FromDays(14));

        var query = new ProEntitlementQuery(new FakeSubscriptionRepository(active));

        Assert.True(await query.IsProAsync(tenant, CancellationToken.None));
    }

    // A subscription that no longer grants (cancelled) → NOT Pro, even though a row exists.
    [Fact]
    public async Task A_Cancelled_Subscription_Is_Not_Pro()
    {
        var cancelled = Subscription.StartTrial(SubscriptionSubject.Practitioner(PlatformActorId.New()), SubscriptionPlan.Pro, BillingPeriod.Month, DateTimeOffset.UtcNow, TimeSpan.FromDays(14));
        cancelled.Cancel(DateTimeOffset.UtcNow);

        var query = new ProEntitlementQuery(new FakeSubscriptionRepository(cancelled));

        Assert.False(await query.IsProAsync(PlatformActorId.New(), CancellationToken.None));
    }

    // #4476 — IsAtLeastAsync is a NEW capability alongside IsProAsync, not a replacement: a Starter
    // subject still passes the existing any-paid-tier IsProAsync check, but must fail an at-least-Business
    // rank check even though it holds a live, granting subscription.
    [Fact]
    public async Task A_Starter_Subject_Passes_IsPro_But_Fails_AtLeast_Business()
    {
        var tenant = TenantId.New();
        var starter = Subscription.StartTrial(SubscriptionSubject.Studio(tenant), SubscriptionPlan.Starter, BillingPeriod.Month, DateTimeOffset.UtcNow, TimeSpan.FromDays(14));

        var query = new ProEntitlementQuery(new FakeSubscriptionRepository(starter));

        Assert.True(await query.IsProAsync(tenant, CancellationToken.None));
        Assert.False(await query.IsAtLeastAsync(tenant, ProTier.Business, CancellationToken.None));
    }

    [Fact]
    public async Task A_Business_Subject_Passes_AtLeast_Every_Tier()
    {
        var actor = PlatformActorId.New();
        var business = Subscription.StartTrial(SubscriptionSubject.Practitioner(actor), SubscriptionPlan.Business, BillingPeriod.Month, DateTimeOffset.UtcNow, TimeSpan.FromDays(14));

        var query = new ProEntitlementQuery(new FakeSubscriptionRepository(business));

        Assert.True(await query.IsAtLeastAsync(actor, ProTier.Starter, CancellationToken.None));
        Assert.True(await query.IsAtLeastAsync(actor, ProTier.Growth, CancellationToken.None));
        Assert.True(await query.IsAtLeastAsync(actor, ProTier.Business, CancellationToken.None));
    }

    [Fact]
    public async Task A_Subject_With_No_Subscription_Fails_Every_Tier_Check()
    {
        var query = new ProEntitlementQuery(new FakeSubscriptionRepository(null));

        Assert.False(await query.IsAtLeastAsync(TenantId.New(), ProTier.Starter, CancellationToken.None));
        Assert.False(await query.IsAtLeastAsync(PlatformActorId.New(), ProTier.Starter, CancellationToken.None));
    }

    private sealed class FakeSubscriptionRepository : ISubscriptionRepository
    {
        private readonly Subscription? _subscription;
        public FakeSubscriptionRepository(Subscription? subscription) => _subscription = subscription;
        public Task<Subscription?> FindBySubjectAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
            => Task.FromResult(_subscription);
        public Task<IReadOnlyList<Subscription>> FindDueForChargeAsync(DateTimeOffset now, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Subscription>>([]);
        public Task<IReadOnlyList<Subscription>> FindStuckInFlightAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Subscription>>([]);
        public Task<IReadOnlyList<Subscription>> FindTrialsToExpireAsync(DateTimeOffset now, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Subscription>>([]);
        public Task<IReadOnlyList<Subscription>> FindDueForCancellationAsync(DateTimeOffset now, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Subscription>>([]);
        public Task<IReadOnlyList<Subscription>> ListAllAsync(int limit, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Subscription>>(_subscription is null ? [] : [_subscription]);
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

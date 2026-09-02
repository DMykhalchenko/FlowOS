using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #4901 — the live, act-triggered sibling of GrandfatherProTrialHandlerTests: a subject that fails a Pro
// gate and has NEVER had a subscription gets one, granted through the same handler and thus the same
// invariants (idempotent, never re-grants a lapsed trial). This suite proves only the two entry points
// (tenant/practitioner) map onto the right subject and the right answer — the grant mechanics themselves
// are GrandfatherProTrialHandler's own coverage.
public sealed class ProTrialGrantServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 2, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task EnsureTrialAsync_ForATenantWithNoSubscription_GrantsATrialAndReturnsTrue()
    {
        var repo = new FakeSubscriptionRepository();
        var tenant = TenantId.New();
        var service = new ProTrialGrantService(new GrandfatherProTrialHandler(repo), FixedClock(Now));

        var granted = await service.EnsureTrialAsync(tenant, CancellationToken.None);

        Assert.True(granted);
        var sub = Assert.Single(repo.Stored);
        Assert.Equal(SubscriptionSubject.Studio(tenant), sub.Subject);
        Assert.Equal(SubscriptionStatus.Trialing, sub.Status);
        Assert.True(sub.GrantsPro(Now));
    }

    [Fact]
    public async Task EnsureTrialAsync_ForAPractitionerWithNoSubscription_GrantsATrialAndReturnsTrue()
    {
        var repo = new FakeSubscriptionRepository();
        var actor = PlatformActorId.New();
        var service = new ProTrialGrantService(new GrandfatherProTrialHandler(repo), FixedClock(Now));

        var granted = await service.EnsureTrialAsync(actor, CancellationToken.None);

        Assert.True(granted);
        var sub = Assert.Single(repo.Stored);
        Assert.Equal(SubscriptionSubject.Practitioner(actor), sub.Subject);
    }

    // Idempotent by construction: a subject with ANY existing subscription — including one whose trial
    // already lapsed — is never re-granted, so a second act at the gate refuses again rather than resetting
    // the runway.
    [Fact]
    public async Task EnsureTrialAsync_ForASubjectThatAlreadyHasASubscription_GrantsNothingAndReturnsFalse()
    {
        var tenant = TenantId.New();
        var lapsed = Subscription.StartTrial(
            SubscriptionSubject.Studio(tenant), SubscriptionPlan.Pro, BillingPeriod.Month,
            Now.AddDays(-30), TimeSpan.FromDays(14));
        lapsed.ExpireTrial(Now.AddDays(-16));
        var repo = new FakeSubscriptionRepository(lapsed);
        var service = new ProTrialGrantService(new GrandfatherProTrialHandler(repo), FixedClock(Now));

        var granted = await service.EnsureTrialAsync(tenant, CancellationToken.None);

        Assert.False(granted);
        Assert.Single(repo.Stored);
        Assert.Equal(0, repo.SaveCount);
    }

    [Fact]
    public async Task EnsureTrialAsync_IsIdempotentAcrossRepeatedActs()
    {
        var repo = new FakeSubscriptionRepository();
        var tenant = TenantId.New();
        var service = new ProTrialGrantService(new GrandfatherProTrialHandler(repo), FixedClock(Now));

        var first = await service.EnsureTrialAsync(tenant, CancellationToken.None);
        var second = await service.EnsureTrialAsync(tenant, CancellationToken.None);

        Assert.True(first);
        Assert.False(second);
        Assert.Single(repo.Stored);
    }

    private static TimeProvider FixedClock(DateTimeOffset now) => new FakeTimeProvider(now);

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

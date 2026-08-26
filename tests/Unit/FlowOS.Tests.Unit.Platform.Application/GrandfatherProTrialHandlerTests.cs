using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #3185 — the Pro cutover backfill grants a time-boxed trial to every existing Shop/Gamification studio
// that has no subscription yet, and NEVER touches one that already has any subscription (so a lapsed trial
// is not re-granted on the next boot). Pure orchestration over the Subscription aggregate, fully unit-tested.
public sealed class GrandfatherProTrialHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 22, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Trial = TimeSpan.FromDays(14);

    private static SubscriptionSubject Studio() => SubscriptionSubject.Studio(TenantId.New());

    private static Task<int> Grant(FakeSubscriptionRepository repo, params SubscriptionSubject[] subjects)
        => new GrandfatherProTrialHandler(repo).GrantAsync(subjects, Now, Trial, CancellationToken.None);

    [Fact]
    public async Task Grant_StartsAProTrialForASubjectWithNoSubscription()
    {
        var repo = new FakeSubscriptionRepository();
        var subject = Studio();

        var granted = await Grant(repo, subject);

        Assert.Equal(1, granted);
        var sub = Assert.Single(repo.Stored);
        Assert.Equal(subject, sub.Subject);
        Assert.Equal(SubscriptionPlan.Pro, sub.Plan);
        Assert.Equal(SubscriptionStatus.Trialing, sub.Status);
        Assert.Equal(Now + Trial, sub.TrialEndsAt);
        Assert.True(sub.GrantsPro(Now));
    }

    [Fact]
    public async Task Grant_RaisesSubscriptionTrialStarted()
    {
        var repo = new FakeSubscriptionRepository();

        await Grant(repo, Studio());

        Assert.Contains(repo.Stored[0].DomainEvents, e => e is SubscriptionTrialStarted);
    }

    [Fact]
    public async Task Grant_CommitsOnceForTheWholeBatch()
    {
        var repo = new FakeSubscriptionRepository();

        await Grant(repo, Studio(), Studio(), Studio());

        Assert.Equal(3, repo.Stored.Count);
        Assert.Equal(1, repo.SaveCount);
    }

    [Fact]
    public async Task Grant_SkipsASubjectThatAlreadyHasASubscription()
    {
        var subject = Studio();
        var existing = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddMonths(-1), Trial);
        var repo = new FakeSubscriptionRepository(existing);

        var granted = await Grant(repo, subject);

        Assert.Equal(0, granted);
        Assert.Single(repo.Stored); // only the pre-existing one — nothing added.
        Assert.Equal(0, repo.SaveCount); // nothing to commit.
    }

    [Fact]
    public async Task Grant_DoesNotReGrantALapsedSubscription()
    {
        var subject = Studio();
        var cancelled = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddMonths(-2), Trial);
        cancelled.Cancel(Now.AddMonths(-1));
        var repo = new FakeSubscriptionRepository(cancelled);

        var granted = await Grant(repo, subject);

        Assert.Equal(0, granted);
        Assert.Single(repo.Stored);
        Assert.Equal(SubscriptionStatus.Cancelled, repo.Stored[0].Status); // untouched, still lapsed.
    }

    [Fact]
    public async Task Grant_OnlyTheSubjectsWithoutASubscriptionInAMixedSet()
    {
        var withSub = Studio();
        var existing = Subscription.StartTrial(withSub, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddMonths(-1), Trial);
        var repo = new FakeSubscriptionRepository(existing);
        var fresh1 = Studio();
        var fresh2 = Studio();

        var granted = await Grant(repo, fresh1, withSub, fresh2);

        Assert.Equal(2, granted);
        Assert.Equal(3, repo.Stored.Count);
        Assert.Contains(repo.Stored, s => s.Subject == fresh1 && s.Status == SubscriptionStatus.Trialing);
        Assert.Contains(repo.Stored, s => s.Subject == fresh2 && s.Status == SubscriptionStatus.Trialing);
    }

    [Fact]
    public async Task Grant_IsIdempotentAcrossReRuns()
    {
        var repo = new FakeSubscriptionRepository();
        var subject = Studio();

        var first = await Grant(repo, subject);
        var second = await Grant(repo, subject);

        Assert.Equal(1, first);
        Assert.Equal(0, second); // the second boot re-runs and grants nothing.
        Assert.Single(repo.Stored);
    }

    [Fact]
    public async Task Grant_OnAnEmptySetIsANoOpAndDoesNotCommit()
    {
        var repo = new FakeSubscriptionRepository();

        var granted = await Grant(repo);

        Assert.Equal(0, granted);
        Assert.Empty(repo.Stored);
        Assert.Equal(0, repo.SaveCount);
    }
}

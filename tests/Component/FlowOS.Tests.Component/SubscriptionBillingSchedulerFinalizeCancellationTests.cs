// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics.Metrics;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #11443 (the hotspot «SubscriptionBillingScheduler.RunFinalizeCancellationSweepAsync», complexity 24, 0 % of it ran): #4482 — a
// subject who asked to leave keeps what they paid for, and THIS sweep is the only place that ends the row, once the trial or the
// paid period has actually run out. What it must not do is as much the point as what it does: cut a period short, cancel a row
// nobody asked to cancel, cancel under a charge in flight, or let one row's failure stop the rest. The real scheduler runs over a
// double of the repository.
public sealed class SubscriptionBillingSchedulerFinalizeCancellationTests
{
    // The scheduler reads the real clock; instants far on either side of today keep that read from deciding anything.
    private static readonly DateTimeOffset LongAgo = new(2020, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset FarAhead = new(2099, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly ISubscriptionRepository _repo = Substitute.For<ISubscriptionRepository>();
    private readonly List<Subscription> _due = [];
    private readonly Dictionary<SubscriptionSubject, Subscription> _stored = [];
    private readonly Dictionary<SubscriptionSubject, Exception> _failing = [];
    private int _saves;

    public SubscriptionBillingSchedulerFinalizeCancellationTests()
    {
        _repo.FindDueForCancellationAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IReadOnlyList<Subscription>>(_due.ToList()));
        _repo.FindBySubjectAsync(Arg.Any<SubscriptionSubject>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var subject = call.ArgAt<SubscriptionSubject>(0);
                return _failing.TryGetValue(subject, out var failure)
                    ? throw failure
                    : Task.FromResult<Subscription?>(_stored.GetValueOrDefault(subject));
            });
        _repo.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _saves++;
            return Task.CompletedTask;
        });
    }

    private SubscriptionBillingScheduler Sut()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_repo);
        var registration = new WorkerHeartbeatRegistration(
            typeof(SubscriptionBillingScheduler),
            "subscription-billing-scheduler",
            SubscriptionBillingScheduler.SweepInterval,
            WorkerHeartbeatServiceCollectionExtensions.StalenessThresholdFor(
                SubscriptionBillingScheduler.SweepInterval,
                WorkerHeartbeatServiceCollectionExtensions.DefaultStalenessFactor));
        var registry = new WorkerHeartbeatRegistry(
            TimeProvider.System,
            new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>());

        return new SubscriptionBillingScheduler(
            new WorkerHeartbeatContext(registry, [registration]),
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            NullLogger<SubscriptionBillingScheduler>.Instance);
    }

    private Subscription Added(Subscription subscription, bool stored = true)
    {
        _due.Add(subscription);
        if (stored)
            _stored[subscription.Subject] = subscription;
        return subscription;
    }

    private static Subscription Trial(DateTimeOffset startedAt, bool cancellationRequested = true)
    {
        var subscription = Subscription.StartTrial(
            SubscriptionSubject.Studio(TenantId.New()), SubscriptionPlan.Pro, BillingPeriod.Month, startedAt, TimeSpan.FromDays(14));
        if (cancellationRequested)
            subscription.ScheduleCancellation(startedAt);
        return subscription;
    }

    private static Subscription Active(DateTimeOffset periodEndsAt, bool cancellationRequested = true)
    {
        var subscription = Trial(LongAgo, cancellationRequested: false);
        subscription.Activate(LongAgo, periodEndsAt);
        if (cancellationRequested)
            subscription.ScheduleCancellation(LongAgo);
        return subscription;
    }

    [Fact]
    public async Task ATrialThatHasEnded_WithACancellationRequested_IsCancelled()
    {
        var subscription = Added(Trial(LongAgo));

        await Sut().RunFinalizeCancellationSweepAsync(CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Cancelled, subscription.Status);
        Assert.False(subscription.CancelRequested);
        Assert.NotNull(subscription.CancelledAt);
        Assert.Equal(1, _saves);
    }

    [Fact]
    public async Task AnActiveSubscriptionPastItsPeriod_WithACancellationRequested_IsCancelled()
    {
        var subscription = Added(Active(LongAgo.AddDays(30)));

        await Sut().RunFinalizeCancellationSweepAsync(CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Cancelled, subscription.Status);
        Assert.Equal(1, _saves);
    }

    [Fact]
    public async Task ASubscriptionNobodyAskedToCancel_IsLeftAlone()
    {
        var subscription = Added(Active(LongAgo.AddDays(30), cancellationRequested: false));

        await Sut().RunFinalizeCancellationSweepAsync(CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        Assert.Equal(0, _saves);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACancellationWhosePeriodHasNotEnded_IsLeftRunningUntilItDoes(bool trial)
    {
        var subscription = Added(trial ? Trial(FarAhead) : Active(FarAhead));
        var before = subscription.Status;

        await Sut().RunFinalizeCancellationSweepAsync(CancellationToken.None);

        Assert.Equal(before, subscription.Status);
        Assert.True(subscription.CancelRequested);
        Assert.Equal(0, _saves);
    }

    [Fact]
    public async Task APastDueSubscription_IsNotCancelledByTheSweep()
    {
        var subscription = Active(LongAgo.AddDays(30));
        subscription.MarkPastDue(LongAgo.AddDays(31));
        Added(subscription);

        await Sut().RunFinalizeCancellationSweepAsync(CancellationToken.None);

        Assert.Equal(SubscriptionStatus.PastDue, subscription.Status);
        Assert.Equal(0, _saves);
    }

    [Fact]
    public async Task AChargeThatSlippedInAfterTheSnapshot_IsNotCancelledUnderneath()
    {
        var subscription = Active(LongAgo.AddDays(30));
        subscription.AttachPaymentMethod(BillingPaymentMethodId.New(), LongAgo);
        subscription.BeginCharge("order-1", BillingChargePurpose.Renewal, LongAgo.AddDays(30));
        Added(subscription);

        await Sut().RunFinalizeCancellationSweepAsync(CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        Assert.NotNull(subscription.ChargeInitiatedAt);
        Assert.Equal(0, _saves);
    }

    [Fact]
    public async Task ASubscriptionThatIsGoneWhenItIsReloaded_IsSkippedWithoutAnError()
    {
        Added(Trial(LongAgo), stored: false);

        await Sut().RunFinalizeCancellationSweepAsync(CancellationToken.None);

        Assert.Equal(0, _saves);
    }

    [Fact]
    public async Task OneRowThatFails_DoesNotStopTheRestOfTheSweep()
    {
        var broken = Added(Trial(LongAgo));
        var healthy = Added(Trial(LongAgo));
        _failing[broken.Subject] = new InvalidOperationException("one row's failure");

        await Sut().RunFinalizeCancellationSweepAsync(CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Trialing, broken.Status);
        Assert.Equal(SubscriptionStatus.Cancelled, healthy.Status);
        Assert.Equal(1, _saves);
    }

    [Fact]
    public async Task ACancelledHost_IsNotSwallowedAsARowFailure()
    {
        var first = Added(Trial(LongAgo));
        var second = Added(Trial(LongAgo));
        _failing[first.Subject] = new OperationCanceledException();

        await Assert.ThrowsAsync<OperationCanceledException>(() => Sut().RunFinalizeCancellationSweepAsync(CancellationToken.None));

        Assert.Equal(SubscriptionStatus.Trialing, second.Status);
        Assert.Equal(0, _saves);
    }

    [Fact]
    public async Task WhenNothingIsDue_NothingIsLoadedOrSaved()
    {
        await Sut().RunFinalizeCancellationSweepAsync(CancellationToken.None);

        await _repo.DidNotReceiveWithAnyArgs().FindBySubjectAsync(default, default);
        Assert.Equal(0, _saves);
    }
}

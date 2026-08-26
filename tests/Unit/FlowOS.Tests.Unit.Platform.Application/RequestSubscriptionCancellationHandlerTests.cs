// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #4482 — the handler is a thin orchestration layer over Subscription.ScheduleCancellation; the domain
// guard tests (Subscription.cs) cover the actual rules, this covers "found → schedules → saves once" and
// the not-found caller-bug guard.
public sealed class RequestSubscriptionCancellationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 26, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Trial = TimeSpan.FromDays(14);

    private static SubscriptionSubject Studio() => SubscriptionSubject.Studio(TenantId.New());

    [Fact]
    public async Task HandleAsync_SchedulesCancellation_AndSavesOnce()
    {
        var subject = Studio();
        var sub = Subscription.StartTrial(subject, SubscriptionPlan.Starter, BillingPeriod.Month, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));
        var repo = new FakeSubscriptionRepository(sub);
        var handler = new RequestSubscriptionCancellationHandler(repo);

        await handler.HandleAsync(new RequestSubscriptionCancellationCommand(subject), Now, CancellationToken.None);

        Assert.True(sub.CancelRequested);
        Assert.Equal(SubscriptionStatus.Active, sub.Status); // deferred — never touches Status itself
        Assert.Equal(1, repo.SaveCount);
    }

    [Fact]
    public async Task HandleAsync_ForASubjectWithNoSubscription_Throws()
    {
        var repo = new FakeSubscriptionRepository();
        var handler = new RequestSubscriptionCancellationHandler(repo);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new RequestSubscriptionCancellationCommand(Studio()), Now, CancellationToken.None));
        Assert.Equal("platform.subscription.not_found", ex.Message);
        Assert.Equal(0, repo.SaveCount);
    }

    [Fact]
    public async Task HandleAsync_PropagatesTheDomainGuard_OnAnAlreadyScheduledSubscription()
    {
        var subject = Studio();
        var sub = Subscription.StartTrial(subject, SubscriptionPlan.Starter, BillingPeriod.Month, Now, Trial);
        sub.Activate(Now, Now + TimeSpan.FromDays(30));
        sub.ScheduleCancellation(Now);
        var repo = new FakeSubscriptionRepository(sub);
        var handler = new RequestSubscriptionCancellationHandler(repo);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new RequestSubscriptionCancellationCommand(subject), Now, CancellationToken.None));
        Assert.Equal("platform.subscription.cancellation_already_scheduled", ex.Message);
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #5985/DEC-140 — the five operator lifecycle actions. Each stages exactly one audit entry in the same
// unit of work as the domain change (AccountControlHandler's own precedent) and refuses a reason shorter
// than SubscriptionOperatorActionRules.MinReasonLength before the aggregate is even touched.
public sealed class SubscriptionOperatorActionHandlerTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
    private static readonly DateTimeOffset Now = new(2026, 9, 22, 12, 0, 0, TimeSpan.Zero);
    private const string Reason = "The subject emailed asking for this";

    private static (SubscriptionOperatorActionHandler Handler, FakeSubscriptionRepository Repo, RecordingOperatorAuditRepository Audit) MakeHandler(Subscription? seed)
    {
        var repo = seed is null ? new FakeSubscriptionRepository() : new FakeSubscriptionRepository(seed);
        var audit = new RecordingOperatorAuditRepository();
        return (new SubscriptionOperatorActionHandler(repo, new OperatorAuditTrail(audit)), repo, audit);
    }

    [Fact]
    public async Task ExtendTrialAsync_ExtendsTheTrial_AndStagesOneAuditEntry()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        var (handler, repo, audit) = MakeHandler(sub);

        await handler.ExtendTrialAsync(new ExtendSubscriptionTrialCommand(TestOperator.Context, Subject, 7, Reason), Now, CancellationToken.None);

        Assert.True(sub.TrialExtended);
        Assert.Equal(1, repo.SaveCount);
        Assert.Equal(OperatorAuditActions.SubscriptionsTrialExtend, Assert.Single(audit.Entries).Action);
    }

    [Fact]
    public async Task ExtendTrialAsync_WithAReasonTooShort_Throws_AndTouchesNeitherTheAggregateNorTheAudit()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        var (handler, repo, audit) = MakeHandler(sub);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.ExtendTrialAsync(
            new ExtendSubscriptionTrialCommand(TestOperator.Context, Subject, 7, "short"), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.reason_required", ex.Message);
        Assert.False(sub.TrialExtended);
        Assert.Equal(0, repo.SaveCount);
        Assert.Empty(audit.Entries);
    }

    private static Subscription PastDueRow()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-40), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Now.AddDays(-40));
        sub.Activate(Now.AddDays(-35), Now.AddDays(-5));
        sub.MarkPastDue(Now.AddDays(-4));
        return sub;
    }

    // DEC-320 — the one «відстрочка»: one audit entry with its reason, in the same unit of work as the change.
    [Fact]
    public async Task GrantGraceAsync_GrantsTheGrace_AndStagesOneAuditEntryWithTheReason()
    {
        var sub = PastDueRow();
        var (handler, repo, audit) = MakeHandler(sub);

        await handler.GrantGraceAsync(new GrantSubscriptionGraceCommand(TestOperator.Context, Subject, 7, Reason), Now, CancellationToken.None);

        Assert.Equal(Now.AddDays(7), sub.GraceUntil);
        Assert.Equal(1, repo.SaveCount);
        var entry = Assert.Single(audit.Entries);
        Assert.Equal(OperatorAuditActions.SubscriptionsGraceGrant, entry.Action);
    }

    [Fact]
    public async Task GrantGraceAsync_WithAReasonTooShort_Throws_AndTouchesNeitherTheAggregateNorTheAudit()
    {
        var sub = PastDueRow();
        var (handler, repo, audit) = MakeHandler(sub);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.GrantGraceAsync(
            new GrantSubscriptionGraceCommand(TestOperator.Context, Subject, 7, "short"), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.reason_required", ex.Message);
        Assert.Null(sub.GraceUntil);
        Assert.Equal(0, repo.SaveCount);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task GrantGraceAsync_ASecondTime_IsRefused_AndWritesNoSecondAuditEntry()
    {
        var sub = PastDueRow();
        var (handler, _, audit) = MakeHandler(sub);
        await handler.GrantGraceAsync(new GrantSubscriptionGraceCommand(TestOperator.Context, Subject, 2, Reason), Now, CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.GrantGraceAsync(
            new GrantSubscriptionGraceCommand(TestOperator.Context, Subject, 2, Reason), Now.AddDays(1), CancellationToken.None));

        Assert.Single(audit.Entries);
    }

    [Fact]
    public async Task RetryChargeAsync_ArmsNextChargeAtNow_AndStagesOneAuditEntry()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-30), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Now.AddDays(-30));
        sub.Activate(Now.AddDays(-30), Now);
        sub.RecordChargeFailure(Now, new DunningPolicy(3, [TimeSpan.FromDays(1), TimeSpan.FromDays(3)])); // -> PastDue
        var (handler, repo, audit) = MakeHandler(sub);

        var retryAt = Now.AddHours(1);
        await handler.RetryChargeAsync(new RetrySubscriptionChargeCommand(TestOperator.Context, Subject, Reason), retryAt, CancellationToken.None);

        Assert.Equal(retryAt, sub.NextChargeAt);
        Assert.Equal(1, repo.SaveCount);
        Assert.Equal(OperatorAuditActions.SubscriptionsChargeRetry, Assert.Single(audit.Entries).Action);
    }

    [Fact]
    public async Task StopDunningAsync_ThenRestartDunningAsync_RoundTrips_EachStagingOneAuditEntry()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-30), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Now.AddDays(-30));
        sub.Activate(Now.AddDays(-30), Now);
        sub.RecordChargeFailure(Now, new DunningPolicy(3, [TimeSpan.FromDays(1), TimeSpan.FromDays(3)]));
        var (handler, repo, audit) = MakeHandler(sub);

        await handler.StopDunningAsync(new StopSubscriptionDunningCommand(TestOperator.Context, Subject, Reason), Now, CancellationToken.None);
        Assert.NotNull(sub.DunningHeldAt);

        await handler.RestartDunningAsync(new RestartSubscriptionDunningCommand(TestOperator.Context, Subject, Reason), Now.AddHours(1), CancellationToken.None);
        Assert.Null(sub.DunningHeldAt);

        Assert.Equal(2, repo.SaveCount);
        Assert.Collection(audit.Entries,
            e => Assert.Equal(OperatorAuditActions.SubscriptionsDunningStop, e.Action),
            e => Assert.Equal(OperatorAuditActions.SubscriptionsDunningRestart, e.Action));
    }

    [Fact]
    public async Task CancelAsync_SchedulesTheCancellation_AndStagesOneAuditEntry()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-30), TimeSpan.FromDays(14));
        sub.AttachPaymentMethod(BillingPaymentMethodId.New(), Now.AddDays(-30));
        sub.Activate(Now.AddDays(-30), Now.AddDays(30));
        var (handler, repo, audit) = MakeHandler(sub);

        await handler.CancelAsync(new CancelSubscriptionByOperatorCommand(TestOperator.Context, Subject, "Subject wrote in on 2026-09-20 asking to leave"), Now, CancellationToken.None);

        Assert.True(sub.CancelRequested);
        Assert.Equal(SubscriptionStatus.Active, sub.Status); // ScheduleCancellation — not immediate
        Assert.Equal(1, repo.SaveCount);
        Assert.Equal(OperatorAuditActions.SubscriptionsCancel, Assert.Single(audit.Entries).Action);
    }

    [Fact]
    public async Task AnyAction_OnASubjectWithNoSubscription_Throws()
    {
        var (handler, _, _) = MakeHandler(null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.RetryChargeAsync(
            new RetrySubscriptionChargeCommand(TestOperator.Context, Subject, Reason), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.not_found", ex.Message);
    }
}

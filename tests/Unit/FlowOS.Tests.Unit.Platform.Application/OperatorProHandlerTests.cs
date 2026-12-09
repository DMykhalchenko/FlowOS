// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// DEC-415 (#10646) — the operator grants and suspends Pro. Each stages exactly one audit entry with the reason in the same unit of work; a missing reason
// stops before anything moves; a subject with no row gets one, already Active and comped.
public sealed class OperatorProHandlerTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
    private static readonly DateTimeOffset Now = new(2026, 11, 17, 12, 0, 0, TimeSpan.Zero);
    private const string Reason = "Partner studio, agreed with the owner";

    private static (OperatorProHandler Handler, FakeSubscriptionRepository Repo, RecordingOperatorAuditRepository Audit) Make(Subscription? seed)
    {
        var repo = seed is null ? new FakeSubscriptionRepository() : new FakeSubscriptionRepository(seed);
        var audit = new RecordingOperatorAuditRepository();
        return (new OperatorProHandler(repo, new OperatorAuditTrail(audit)), repo, audit);
    }

    [Fact]
    public async Task Grant_ForASubjectWithNoRow_CreatesAnActiveCompedRow_AndStagesOneAuditEntry()
    {
        var (handler, repo, audit) = Make(null);

        await handler.GrantAsync(new GrantProByOperatorCommand(Subject, Reason, null, TestOperator.Context), Now, CancellationToken.None);

        var created = await repo.FindBySubjectAsync(Subject, CancellationToken.None);
        Assert.NotNull(created);
        Assert.Equal(SubscriptionStatus.Active, created!.Status);
        Assert.True(created.Discount is { IsFullComp: true });
        Assert.True(created.GrantsPro(Now));
        Assert.Equal(OperatorAuditActions.SubscriptionsProGrant, Assert.Single(audit.Entries).Action);
    }

    [Fact]
    public async Task Grant_ForASuspendedRow_BringsItBackToActive_WithTheComp()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-40), TimeSpan.FromDays(14));
        sub.ExpireTrial(Now.AddDays(-20));
        var (handler, _, audit) = Make(sub);
        Assert.False(sub.GrantsPro(Now));

        await handler.GrantAsync(new GrantProByOperatorCommand(Subject, Reason, 3, TestOperator.Context), Now, CancellationToken.None);

        Assert.True(sub.GrantsPro(Now));
        Assert.Equal(3, sub.Discount!.Value.RemainingPeriods);
        Assert.Single(audit.Entries);
    }

    [Fact]
    public async Task Grant_ForAnActiveCompedRow_IsRefused_AndNothingIsStaged()
    {
        var (handler, repo, audit) = Make(null);
        await handler.GrantAsync(new GrantProByOperatorCommand(Subject, Reason, null, TestOperator.Context), Now, CancellationToken.None);
        var savesBefore = repo.SaveCount;
        var auditBefore = audit.Entries.Count;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.GrantAsync(new GrantProByOperatorCommand(Subject, Reason, null, TestOperator.Context), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.already_granted", ex.Message);
        Assert.Equal(savesBefore, repo.SaveCount);
        Assert.Equal(auditBefore, audit.Entries.Count);
    }

    [Fact]
    public async Task Grant_WithoutAReason_StopsBeforeTheAggregateAndTheAudit()
    {
        var (handler, repo, audit) = Make(null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.GrantAsync(new GrantProByOperatorCommand(Subject, "short", null, TestOperator.Context), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.reason_required", ex.Message);
        Assert.Null(await repo.FindBySubjectAsync(Subject, CancellationToken.None));
        Assert.Empty(audit.Entries);
    }

    [Theory]
    [InlineData(SubscriptionStatus.Trialing)]
    [InlineData(SubscriptionStatus.Active)]
    public async Task Suspend_TakesProBack_KeepsTheComp_AndStagesOneAuditEntry(SubscriptionStatus status)
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        if (status == SubscriptionStatus.Active)
            sub.GrantByOperator(Now, Reason, null);
        var (handler, _, audit) = Make(sub);
        Assert.True(sub.GrantsPro(Now));

        await handler.SuspendAsync(new SuspendProByOperatorCommand(Subject, "Support case closed, comp ended", TestOperator.Context), Now, CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Suspended, sub.Status);
        Assert.False(sub.GrantsPro(Now));
        Assert.Equal(OperatorAuditActions.SubscriptionsProSuspend, Assert.Single(audit.Entries).Action);
    }

    [Fact]
    public async Task LiftSuspension_ReturnsTheRowWithoutAComp_AndStagesOneAuditEntry()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        var (handler, _, audit) = Make(sub);
        await handler.SuspendAsync(new SuspendProByOperatorCommand(Subject, "Support case closed, comp ended", TestOperator.Context), Now, CancellationToken.None);

        await handler.LiftSuspensionAsync(new LiftProSuspensionByOperatorCommand(Subject, "Suspended by mistake", TestOperator.Context), Now.AddDays(1), CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Trialing, sub.Status);
        Assert.Null(sub.Discount);
        Assert.Equal(OperatorAuditActions.SubscriptionsProLift, audit.Entries.Last().Action);
        Assert.Equal(2, audit.Entries.Count);
    }

    [Fact]
    public async Task LiftSuspension_NeedsAReason_AndASuspendedRow()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        var (handler, _, audit) = Make(sub);

        var noReason = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.LiftSuspensionAsync(new LiftProSuspensionByOperatorCommand(Subject, " ", TestOperator.Context), Now, CancellationToken.None));
        var notSuspended = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.LiftSuspensionAsync(new LiftProSuspensionByOperatorCommand(Subject, "Suspended by mistake", TestOperator.Context), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.reason_required", noReason.Message);
        Assert.Equal("platform.subscription.not_suspended_by_operator", notSuspended.Message);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task Suspend_ThenGrantAgain_RestoresPro()
    {
        var (handler, repo, _) = Make(null);
        await handler.GrantAsync(new GrantProByOperatorCommand(Subject, Reason, null, TestOperator.Context), Now, CancellationToken.None);
        await handler.SuspendAsync(new SuspendProByOperatorCommand(Subject, "Support case closed, comp ended", TestOperator.Context), Now, CancellationToken.None);
        var sub = Assert.Single(repo.Stored);

        Assert.False(sub.GrantsPro(Now));
        await handler.GrantAsync(new GrantProByOperatorCommand(Subject, Reason, null, TestOperator.Context), Now, CancellationToken.None);

        Assert.True(sub.GrantsPro(Now));
    }

    [Fact]
    public async Task Suspend_OfASubjectWithNoRow_Throws_NotFound()
    {
        var (handler, _, audit) = Make(null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.SuspendAsync(new SuspendProByOperatorCommand(Subject, "Support case closed, comp ended", TestOperator.Context), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.not_found", ex.Message);
        Assert.Empty(audit.Entries);
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Conversion;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #5971 DoD — every existing platform-admin action writes EXACTLY ONE trail entry carrying the operator's
// PlatformActorId, and a refused action writes none. The entries are STAGED, never saved by the handler
// itself: SaveCount stays 0 on the audit repository, because the aggregate repository's own save is what
// commits them in the same transaction (the same-transaction claim is proved against a real database in
// FlowOS.Tests.Integration.Platform.Privacy → OperatorAuditTransactionTests).
public sealed class OperatorAuditedActionsTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly SubscriptionSubject StudioSubject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));

    private static void AssertOneEntry(
        RecordingOperatorAuditRepository audit, string action, OperatorAuditSubjectKind kind, Guid subjectId, Guid? studioId)
    {
        var entry = Assert.Single(audit.Entries);
        Assert.Equal(TestOperator.Context.Actor, entry.ActorId);
        Assert.Equal(action, entry.Action);
        Assert.Equal(kind, entry.SubjectKind);
        Assert.Equal(subjectId, entry.SubjectId);
        Assert.Equal(studioId, entry.SubjectStudioId);
        Assert.Equal(TestOperator.Context.CorrelationId, entry.CorrelationId);
        Assert.Equal(0, audit.SaveCount);
    }

    private static Subscription TrialingSubscription()
        => Subscription.StartTrial(StudioSubject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));

    // ---- tenant

    [Fact]
    public async Task SuspendTenant_WritesOneEntry_WithTheReason()
    {
        var audit = new RecordingOperatorAuditRepository();
        var (repository, tenant) = ATenant();

        await new SuspendTenantHandler(repository, audit.Trail())
            .HandleAsync(new SuspendTenantCommand(tenant.Id, TestOperator.Context, "non-payment"), CancellationToken.None);

        AssertOneEntry(audit, OperatorAuditActions.TenantsSuspend, OperatorAuditSubjectKind.Studio, tenant.Id.Value, tenant.Id.Value);
        Assert.Equal("non-payment", audit.Entries[0].Reason);
        var change = Assert.Single(audit.Entries[0].Changes);
        Assert.Equal((OperatorAuditFields.TenantStatus, "Active", "Suspended"), (change.Field, change.Before, change.After));
    }

    [Fact]
    public async Task ActivateTenant_WritesOneEntry()
    {
        var audit = new RecordingOperatorAuditRepository();
        var (repository, tenant) = ATenant();
        tenant.Suspend("someone", "suspended in setup", Now);

        await new ActivateTenantHandler(repository, audit.Trail())
            .HandleAsync(new ActivateTenantCommand(tenant.Id, TestOperator.Context, "paid up, checked by phone"), CancellationToken.None);

        AssertOneEntry(audit, OperatorAuditActions.TenantsActivate, OperatorAuditSubjectKind.Studio, tenant.Id.Value, tenant.Id.Value);
        Assert.Equal("paid up, checked by phone", audit.Entries[0].Reason);
        var change = Assert.Single(audit.Entries[0].Changes);
        Assert.Equal((OperatorAuditFields.TenantStatus, "Suspended", "Active"), (change.Field, change.Before, change.After));
    }

    [Fact]
    public async Task DeactivateTenant_WritesOneEntry_WithTheReason()
    {
        var audit = new RecordingOperatorAuditRepository();
        var (repository, tenant) = ATenant();

        await new DeactivateTenantHandler(repository, audit.Trail())
            .HandleAsync(new DeactivateTenantCommand(tenant.Id, TestOperator.Context, "closed for good"), CancellationToken.None);

        AssertOneEntry(audit, OperatorAuditActions.TenantsDeactivate, OperatorAuditSubjectKind.Studio, tenant.Id.Value, tenant.Id.Value);
        Assert.Equal("closed for good", audit.Entries[0].Reason);
        var change = Assert.Single(audit.Entries[0].Changes);
        Assert.Equal((OperatorAuditFields.TenantStatus, "Active", "Deactivated"), (change.Field, change.Before, change.After));
    }

    [Fact]
    public async Task SuspendTenant_ThatIsRefused_WritesNoEntry()
    {
        var audit = new RecordingOperatorAuditRepository();
        var handler = new SuspendTenantHandler(new FakeTenantRepository(), audit.Trail());

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new SuspendTenantCommand(new TenantId(Guid.NewGuid()), TestOperator.Context, "x"), CancellationToken.None));

        Assert.Empty(audit.Entries);
    }

    // The aggregate treats a repeat as a no-op and raises no event; the trail records what CHANGED, so a
    // double-click or a retry must not write an entry for a state change that never happened.
    [Fact]
    public async Task ARepeatedSuspend_WritesNoSecondEntry()
    {
        var audit = new RecordingOperatorAuditRepository();
        var (repository, tenant) = ATenant();
        var handler = new SuspendTenantHandler(repository, audit.Trail());
        var command = new SuspendTenantCommand(tenant.Id, TestOperator.Context, "non-payment");

        var first = await handler.HandleAsync(command, CancellationToken.None);
        var second = await handler.HandleAsync(command, CancellationToken.None);

        Assert.Single(audit.Entries);
        // The caller says «already suspended», never a change that was not made (#5979).
        Assert.True(first.Changed);
        Assert.False(second.Changed);
        Assert.Equal(TenantStatus.Suspended, second.Status);
    }

    [Fact]
    public async Task SuspendWithoutARealReason_IsRefused_AndWritesNoEntry()
    {
        var audit = new RecordingOperatorAuditRepository();
        var (repository, tenant) = ATenant();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new SuspendTenantHandler(repository, audit.Trail())
            .HandleAsync(new SuspendTenantCommand(tenant.Id, TestOperator.Context, "x"), CancellationToken.None));

        Assert.Equal("tenant.reason_required", ex.Message);
        Assert.Empty(audit.Entries);
        Assert.Equal(TenantStatus.Active, tenant.Status);
    }

    [Fact]
    public async Task ActivatingAnAlreadyActiveStudio_WritesNoEntry()
    {
        var audit = new RecordingOperatorAuditRepository();
        var (repository, tenant) = ATenant();

        await new ActivateTenantHandler(repository, audit.Trail())
            .HandleAsync(new ActivateTenantCommand(tenant.Id, TestOperator.Context, "paid up, checked by phone"), CancellationToken.None);

        Assert.Empty(audit.Entries);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("too short")]
    public async Task ActivateTenant_WithoutAReason_IsRefused_AndWritesNoEntry(string reason)
    {
        var audit = new RecordingOperatorAuditRepository();
        var (repository, tenant) = ATenant();
        tenant.Suspend("someone", "suspended in setup", Now);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => new ActivateTenantHandler(repository, audit.Trail())
            .HandleAsync(new ActivateTenantCommand(tenant.Id, TestOperator.Context, reason), CancellationToken.None));

        Assert.Equal("tenant.reason_required", refusal.Message);
        Assert.Empty(audit.Entries);
        Assert.Equal(TenantStatus.Suspended, tenant.Status);
    }

    [Fact]
    public async Task ARepeatedDeactivate_WritesNoSecondEntry()
    {
        var audit = new RecordingOperatorAuditRepository();
        var (repository, tenant) = ATenant();
        var handler = new DeactivateTenantHandler(repository, audit.Trail());
        var command = new DeactivateTenantCommand(tenant.Id, TestOperator.Context, "closed for good");

        await handler.HandleAsync(command, CancellationToken.None);
        await handler.HandleAsync(command, CancellationToken.None);

        Assert.Single(audit.Entries);
    }

    private static (FakeTenantRepository Repository, Tenant Tenant) ATenant()
    {
        var repository = new FakeTenantRepository();
        var tenant = Tenant.Create(new TenantId(Guid.NewGuid()), "Studio A", "studio-a");
        repository.Add(tenant);
        return (repository, tenant);
    }

    // ---- subscriptions

    [Fact]
    public async Task GrantDiscount_WritesOneEntry_AnchoredToTheStudio()
    {
        var audit = new RecordingOperatorAuditRepository();
        var subs = new FakeSubscriptionRepository(TrialingSubscription());

        await new GrantSubscriptionDiscountHandler(subs, audit.Trail())
            .HandleAsync(new GrantSubscriptionDiscountCommand(StudioSubject, 100, "related party", null, TestOperator.Context), CancellationToken.None);

        AssertOneEntry(audit, OperatorAuditActions.SubscriptionsDiscountGrant, OperatorAuditSubjectKind.Subscription, StudioSubject.Id, StudioSubject.Id);
        Assert.Equal("related party", audit.Entries[0].Reason);
    }

    [Fact]
    public async Task GrantDiscount_ForAPractitioner_ReferencesNoStudio()
    {
        var audit = new RecordingOperatorAuditRepository();
        var practitioner = SubscriptionSubject.Practitioner(PlatformActorId.New());
        var subscription = Subscription.StartTrial(practitioner, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));

        await new GrantSubscriptionDiscountHandler(new FakeSubscriptionRepository(subscription), audit.Trail())
            .HandleAsync(new GrantSubscriptionDiscountCommand(practitioner, 50, "promo", 3, TestOperator.Context), CancellationToken.None);

        AssertOneEntry(audit, OperatorAuditActions.SubscriptionsDiscountGrant, OperatorAuditSubjectKind.Subscription, practitioner.Id, studioId: null);
    }

    [Fact]
    public async Task RemoveDiscount_WritesOneEntry()
    {
        var audit = new RecordingOperatorAuditRepository();
        var subscription = TrialingSubscription();
        subscription.GrantDiscount(50, "promo", null, Now);

        await new RemoveSubscriptionDiscountHandler(new FakeSubscriptionRepository(subscription), audit.Trail())
            .HandleAsync(new RemoveSubscriptionDiscountCommand(StudioSubject, TestOperator.Context, "comp ended by agreement"), CancellationToken.None);

        AssertOneEntry(audit, OperatorAuditActions.SubscriptionsDiscountRemove, OperatorAuditSubjectKind.Subscription, StudioSubject.Id, StudioSubject.Id);
    }

    [Fact]
    public async Task RemoveDiscount_WithNothingToRemove_WritesNoEntry()
    {
        var audit = new RecordingOperatorAuditRepository();
        var handler = new RemoveSubscriptionDiscountHandler(new FakeSubscriptionRepository(TrialingSubscription()), audit.Trail());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new RemoveSubscriptionDiscountCommand(StudioSubject, TestOperator.Context, "comp ended by agreement"), CancellationToken.None));

        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task ConfirmInvoiceSettlement_WritesOneEntry()
    {
        var audit = new RecordingOperatorAuditRepository();
        var subscription = TrialingSubscription();
        var invoiceId = subscription.IssueInvoice("INV-1", 150000, Now.AddDays(-1));

        await new ConfirmSubscriptionInvoiceSettlementHandler(new FakeSubscriptionRepository(subscription), audit.Trail())
            .HandleAsync(new ConfirmSubscriptionInvoiceSettlementCommand(StudioSubject, invoiceId, "owner", TestOperator.Context, "paid per bank statement"), Now, CancellationToken.None);

        AssertOneEntry(audit, OperatorAuditActions.SubscriptionsInvoiceConfirm, OperatorAuditSubjectKind.Subscription, StudioSubject.Id, StudioSubject.Id);
    }

    [Fact]
    public async Task ConfirmInvoiceSettlement_ThatIsRepeated_WritesNoSecondEntry()
    {
        var audit = new RecordingOperatorAuditRepository();
        var subscription = TrialingSubscription();
        var invoiceId = subscription.IssueInvoice("INV-1", 150000, Now.AddDays(-1));
        var handler = new ConfirmSubscriptionInvoiceSettlementHandler(new FakeSubscriptionRepository(subscription), audit.Trail());
        var command = new ConfirmSubscriptionInvoiceSettlementCommand(StudioSubject, invoiceId, "owner", TestOperator.Context, "paid per bank statement");
        await handler.HandleAsync(command, Now, CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(command, Now, CancellationToken.None));

        Assert.Single(audit.Entries);
    }

    // ---- conversion lead

    [Theory]
    [InlineData(true, OperatorAuditActions.ConversionLeadsAnswer)]
    [InlineData(false, OperatorAuditActions.ConversionLeadsDismiss)]
    public async Task ResolveConversionLead_WritesOneEntry_PerTheOutcome(bool answered, string action)
    {
        var audit = new RecordingOperatorAuditRepository();
        var repository = new FakeConversionLeadRepository();
        var lead = ConversionLead.Capture("Margaret", "you@example.com", "Lviv", null, null, Now);
        await repository.AddAsync(lead, CancellationToken.None);

        await new ResolveConversionLeadHandler(repository, audit.Trail())
            .HandleAsync(new ResolveConversionLeadCommand(lead.Id, answered, TestOperator.Context, "a reason for the audit"), CancellationToken.None);

        AssertOneEntry(audit, action, OperatorAuditSubjectKind.ConversionLead, lead.Id.Value, studioId: null);
    }

    // ---- feedback submission

    [Fact]
    public async Task StartFeedbackSubmission_WritesOneEntry()
    {
        var audit = new RecordingOperatorAuditRepository();
        var repository = new FakeFeedbackSubmissionRepository();
        var submission = FeedbackSubmission.Capture("Margaret", "you@example.com", "Something looks broken", null, Now);
        await repository.AddAsync(submission, CancellationToken.None);

        await new StartFeedbackSubmissionHandler(repository, audit.Trail())
            .HandleAsync(new StartFeedbackSubmissionCommand(submission.Id, TestOperator.Context, "a reason for the audit"), CancellationToken.None);

        AssertOneEntry(audit, OperatorAuditActions.FeedbackStart, OperatorAuditSubjectKind.FeedbackSubmission, submission.Id.Value, studioId: null);
    }

    [Fact]
    public async Task ResolveFeedbackSubmission_WritesOneEntry()
    {
        var audit = new RecordingOperatorAuditRepository();
        var repository = new FakeFeedbackSubmissionRepository();
        var submission = FeedbackSubmission.Capture("Margaret", "you@example.com", "Something looks broken", null, Now);
        await repository.AddAsync(submission, CancellationToken.None);

        await new ResolveFeedbackSubmissionHandler(repository, audit.Trail())
            .HandleAsync(new ResolveFeedbackSubmissionCommand(submission.Id, TestOperator.Context, "a reason for the audit"), CancellationToken.None);

        AssertOneEntry(audit, OperatorAuditActions.FeedbackResolve, OperatorAuditSubjectKind.FeedbackSubmission, submission.Id.Value, studioId: null);
        Assert.Equal(TestOperator.Context.Actor, submission.ResolvedBy);
    }

    [Fact]
    public async Task LinkFeedbackSubmissionIssue_WritesOneEntry()
    {
        var audit = new RecordingOperatorAuditRepository();
        var repository = new FakeFeedbackSubmissionRepository();
        var submission = FeedbackSubmission.Capture("Margaret", "you@example.com", "Something looks broken", null, Now);
        await repository.AddAsync(submission, CancellationToken.None);

        await new LinkFeedbackSubmissionIssueHandler(repository, audit.Trail())
            .HandleAsync(new LinkFeedbackSubmissionIssueCommand(submission.Id, 6931, TestOperator.Context, "a reason for the audit"), CancellationToken.None);

        AssertOneEntry(audit, OperatorAuditActions.FeedbackLinkIssue, OperatorAuditSubjectKind.FeedbackSubmission, submission.Id.Value, studioId: null);
    }

    // ---- privacy request

    [Theory]
    [InlineData(true, OperatorAuditActions.PrivacyComplete)]
    [InlineData(false, OperatorAuditActions.PrivacyReject)]
    public async Task ResolvePrivacyRequest_ByAnOperator_WritesOneEntry_PerTheOutcome(bool completed, string action)
    {
        var audit = new RecordingOperatorAuditRepository();
        var repository = new FakePrivacyRequestRepository();
        var actorId = PlatformActorId.New();
        await new RequestDataExportHandler(repository).HandleAsync(new RequestDataExportCommand(actorId), CancellationToken.None);
        var request = Assert.Single(await repository.GetAllByActorAsync(actorId, CancellationToken.None));

        await new ResolvePrivacyRequestHandler(repository, audit.Trail()).HandleAsync(
            new ResolvePrivacyRequestCommand(request.Id, completed, "op", "handled by hand", "archive-key", TestOperator.Context),
            CancellationToken.None);

        AssertOneEntry(audit, action, OperatorAuditSubjectKind.PrivacyRequest, request.Id.Value, studioId: null);
        Assert.Equal("handled by hand", audit.Entries[0].Reason);
    }

    // DEC-303 / DEC-306 (#7556): every step is an entry of its own, and the deletion cannot be executed out of order.
    [Fact]
    public async Task AdvancePrivacyRequestStep_WritesOneEntryPerStep_AndRefusesTheExecutionBeforeTheOthers()
    {
        var audit = new RecordingOperatorAuditRepository();
        var repository = new FakePrivacyRequestRepository();
        var actorId = PlatformActorId.New();
        await new RequestAccountDeletionHandler(repository).HandleAsync(new RequestAccountDeletionCommand(actorId), CancellationToken.None);
        var request = Assert.Single(await repository.GetAllByActorAsync(actorId, CancellationToken.None));
        var handler = new AdvancePrivacyRequestStepHandler(repository, audit.Trail(), TimeProvider.System);

        Task Do(PrivacyRequestStepKind kind, int notified = 0, int total = 0) => handler.HandleAsync(
            new AdvancePrivacyRequestStepCommand(request.Id, kind, TestOperator.Context, "op", notified, total, "the reason"), CancellationToken.None);

        var early = await Assert.ThrowsAsync<InvalidOperationException>(() => Do(PrivacyRequestStepKind.Executed));
        Assert.Equal("privacy.steps_incomplete", early.Message);
        Assert.Empty(audit.Entries);

        await Do(PrivacyRequestStepKind.Confirmed);
        await Do(PrivacyRequestStepKind.Found);
        await Do(PrivacyRequestStepKind.SpacesNotified, 3, 3);
        await Do(PrivacyRequestStepKind.Executed);

        Assert.Equal(
            [OperatorAuditActions.PrivacyStepConfirmed, OperatorAuditActions.PrivacyStepFound,
             OperatorAuditActions.PrivacyStepSpacesNotified, OperatorAuditActions.PrivacyStepExecuted],
            audit.Entries.Select(e => e.Action));
        Assert.Equal("3 of 3 · the reason", audit.Entries[2].Reason);
        Assert.Equal(PrivacyRequestStatus.Completed, request.Status);
    }

    [Fact]
    public async Task ResolvePrivacyRequest_BySystem_WritesNoOperatorEntry()
    {
        var audit = new RecordingOperatorAuditRepository();
        var repository = new FakePrivacyRequestRepository();
        var actorId = PlatformActorId.New();
        await new RequestDataExportHandler(repository).HandleAsync(new RequestDataExportCommand(actorId), CancellationToken.None);
        var request = Assert.Single(await repository.GetAllByActorAsync(actorId, CancellationToken.None));

        await new ResolvePrivacyRequestHandler(repository, audit.Trail()).HandleAsync(
            new ResolvePrivacyRequestCommand(request.Id, Completed: true, "system:data-export", null, "archive-key", Operator: null), CancellationToken.None);

        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task ResolvePrivacyRequest_ThatIsRefused_WritesNoEntry()
    {
        var audit = new RecordingOperatorAuditRepository();
        var repository = new FakePrivacyRequestRepository();
        var actorId = PlatformActorId.New();
        await new RequestDataExportHandler(repository).HandleAsync(new RequestDataExportCommand(actorId), CancellationToken.None);
        var request = Assert.Single(await repository.GetAllByActorAsync(actorId, CancellationToken.None));
        var handler = new ResolvePrivacyRequestHandler(repository, audit.Trail());

        // A rejection with no reason is refused by the aggregate (privacy.rejection_reason_required).
        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ResolvePrivacyRequestCommand(request.Id, Completed: false, "op", null, null, TestOperator.Context), CancellationToken.None));

        Assert.Empty(audit.Entries);
    }
}

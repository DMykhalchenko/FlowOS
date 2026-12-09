// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #5163 — confirming an invoice's settlement must drive Activate/Renew through the SAME door
// ReconcileBillingWebhookHandler uses for the acquirer path (its Capture/Renewal success branches), and
// must never grant Pro a second time on a repeat confirmation.
public sealed class ConfirmSubscriptionInvoiceSettlementHandlerTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
    private static readonly DateTimeOffset Now = new(2026, 9, 6, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ConfirmingAFirstInvoice_OnATrialingSubscription_ActivatesIt()
    {
        var subscription = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));
        var invoiceId = subscription.IssueInvoice("INV-1", 150000, Now.AddDays(-1));
        var subs = new FakeSubscriptionRepository(subscription);
        var handler = new ConfirmSubscriptionInvoiceSettlementHandler(subs, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        await handler.HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, invoiceId, "owner@flowos.in.ua", TestOperator.Context, "paid per bank statement"), Now, CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        Assert.True(subscription.CurrentPeriodEndsAt >= Now.AddMonths(1).AddMinutes(-1));
        Assert.Equal(SubscriptionInvoiceStatus.Confirmed, Assert.Single(subscription.Invoices).Status);
        Assert.Equal(1, subs.SaveCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("too short")]
    public async Task ConfirmingWithoutAReason_IsRefused_AndNothingIsChanged(string reason)
    {
        var subscription = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));
        var invoiceId = subscription.IssueInvoice("INV-1", 150000, Now.AddDays(-1));
        var subs = new FakeSubscriptionRepository(subscription);
        var audit = new RecordingOperatorAuditRepository();
        var handler = new ConfirmSubscriptionInvoiceSettlementHandler(subs, new OperatorAuditTrail(audit));

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, invoiceId, "owner@flowos.in.ua", TestOperator.Context, reason), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.reason_required", refusal.Message);
        Assert.Equal(SubscriptionInvoiceStatus.Issued, Assert.Single(subscription.Invoices).Status);
        Assert.Equal(0, subs.SaveCount);
        Assert.Empty(audit.Entries);
    }

    [Fact]
    public async Task ConfirmingARenewalInvoice_OnAnActiveSubscription_Renews_NotActivatesAgain()
    {
        var subscription = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-60), TimeSpan.FromDays(14));
        subscription.Activate(Now.AddDays(-30), Now.AddDays(1));
        var invoiceId = subscription.IssueInvoice("INV-RENEW", 150000, Now);
        var subs = new FakeSubscriptionRepository(subscription);
        var handler = new ConfirmSubscriptionInvoiceSettlementHandler(subs, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));
        subscription.ClearDomainEvents();

        await handler.HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, invoiceId, "owner@flowos.in.ua", TestOperator.Context, "paid per bank statement"), Now, CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        Assert.Single(subscription.DomainEvents.OfType<SubscriptionRenewed>());
        Assert.Empty(subscription.DomainEvents.OfType<SubscriptionActivated>());
    }

    // #11972 (owner ruling 4, 02.12) — an invoice paid while time is left adds its period after that time, not from today:
    // a trial from its end, a paid period from its end.
    [Fact]
    public async Task AnInvoicePaidDuringATrial_StartsThePaidPeriodAtTheTrialEnd()
    {
        var subscription = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));
        var trialEnd = subscription.TrialEndsAt!.Value;
        var invoiceId = subscription.IssueInvoice("INV-T", 150000, Now);
        var handler = new ConfirmSubscriptionInvoiceSettlementHandler(new FakeSubscriptionRepository(subscription), new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        await handler.HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, invoiceId, "owner@flowos.in.ua", TestOperator.Context, "paid per bank statement"), Now, CancellationToken.None);

        Assert.Equal(trialEnd.AddMonths(1), subscription.CurrentPeriodEndsAt);
    }

    [Fact]
    public async Task ARenewalInvoicePaidEarly_KeepsTheDaysLeft()
    {
        var subscription = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-60), TimeSpan.FromDays(14));
        subscription.Activate(Now.AddDays(-30), Now.AddDays(5));
        var invoiceId = subscription.IssueInvoice("INV-EARLY", 150000, Now);
        var handler = new ConfirmSubscriptionInvoiceSettlementHandler(new FakeSubscriptionRepository(subscription), new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        await handler.HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, invoiceId, "owner@flowos.in.ua", TestOperator.Context, "paid per bank statement"), Now, CancellationToken.None);

        Assert.Equal(Now.AddDays(5).AddMonths(1), subscription.CurrentPeriodEndsAt);
    }

    // DoD: "повторное подтверждение не удлиняет период дважды".
    [Fact]
    public async Task ARepeatConfirmation_IsRefused_AndDoesNotAdvanceThePeriodAgain()
    {
        var subscription = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));
        var invoiceId = subscription.IssueInvoice("INV-1", 150000, Now.AddDays(-1));
        var subs = new FakeSubscriptionRepository(subscription);
        var handler = new ConfirmSubscriptionInvoiceSettlementHandler(subs, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        await handler.HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, invoiceId, "owner@flowos.in.ua", TestOperator.Context, "paid per bank statement"), Now, CancellationToken.None);
        var periodEndAfterFirstConfirm = subscription.CurrentPeriodEndsAt;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, invoiceId, "owner@flowos.in.ua", TestOperator.Context, "paid per bank statement"), Now.AddDays(1), CancellationToken.None));

        Assert.Equal("platform.subscription.invoice_already_confirmed", ex.Message);
        Assert.Equal(periodEndAfterFirstConfirm, subscription.CurrentPeriodEndsAt);
        Assert.Equal(1, subs.SaveCount); // the second, refused call never reached SaveChanges
    }

    // Found in review (Tesseract, FlowOS#5203): Cancel -> IssueInvoice -> Confirm must not silently
    // resurrect a Cancelled subscription — ReconcileBillingWebhookHandler's Capture branch excludes
    // Cancelled from the same grant, and this path must match it rather than diverge under an out-of-date
    // comment claiming they already did.
    [Fact]
    public async Task ConfirmingAnInvoice_OnACancelledSubscription_ThrowsAndDoesNotReactivate()
    {
        var subscription = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));
        var invoiceId = subscription.IssueInvoice("INV-1", 150000, Now.AddDays(-1));
        subscription.Cancel(Now);
        var subs = new FakeSubscriptionRepository(subscription);
        var handler = new ConfirmSubscriptionInvoiceSettlementHandler(subs, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, invoiceId, "owner@flowos.in.ua", TestOperator.Context, "paid per bank statement"), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.cancelled_subscription_requires_resubscription", ex.Message);
        Assert.Equal(SubscriptionStatus.Cancelled, subscription.Status);
        Assert.Equal(SubscriptionInvoiceStatus.Issued, Assert.Single(subscription.Invoices).Status); // never confirmed either
        Assert.Equal(0, subs.SaveCount);
    }

    // #12388 — once the operator lifts the suspension, the same confirmation goes through.
    [Fact]
    public async Task ConfirmingAnInvoice_AfterTheOperatorLiftedTheSuspension_Settles()
    {
        var subscription = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));
        var invoiceId = subscription.IssueInvoice("INV-1", 150000, Now.AddDays(-1));
        subscription.SuspendByOperator(Now);
        subscription.LiftOperatorSuspension(Now.AddDays(1));
        var subs = new FakeSubscriptionRepository(subscription);
        var handler = new ConfirmSubscriptionInvoiceSettlementHandler(subs, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        await handler.HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, invoiceId, "owner@flowos.in.ua", TestOperator.Context, "paid per bank statement"), Now.AddDays(1), CancellationToken.None);

        Assert.Equal(SubscriptionInvoiceStatus.Confirmed, Assert.Single(subscription.Invoices).Status);
        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        Assert.Equal(1, subs.SaveCount);
    }

    // #12386 — an invoice settled after the operator's suspension: the invoice stays open and nothing is granted.
    [Fact]
    public async Task ConfirmingAnInvoice_AfterAnOperatorSuspension_ThrowsAndLeavesTheInvoiceOpen()
    {
        var subscription = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));
        var invoiceId = subscription.IssueInvoice("INV-1", 150000, Now.AddDays(-1));
        subscription.SuspendByOperator(Now);
        var subs = new FakeSubscriptionRepository(subscription);
        var handler = new ConfirmSubscriptionInvoiceSettlementHandler(subs, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, invoiceId, "owner@flowos.in.ua", TestOperator.Context, "paid per bank statement"), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.suspended_by_operator", ex.Message);
        Assert.Equal(SubscriptionStatus.Suspended, subscription.Status);
        Assert.Equal(SubscriptionInvoiceStatus.Issued, Assert.Single(subscription.Invoices).Status);
        Assert.Equal(0, subs.SaveCount);
    }

    [Fact]
    public async Task ASubjectWithNoSubscription_Throws()
    {
        var subs = new FakeSubscriptionRepository();
        var handler = new ConfirmSubscriptionInvoiceSettlementHandler(subs, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, SubscriptionInvoiceId.New(), "owner@flowos.in.ua", TestOperator.Context, "paid per bank statement"), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.not_found", ex.Message);
    }

    // #12376 — the invoice carries the period it was priced for, whatever the row held, and confirming it grants that period.
    [Theory]
    [InlineData(BillingPeriod.Month, BillingPeriod.Year, true)]
    [InlineData(BillingPeriod.Year, BillingPeriod.Month, true)]
    [InlineData(BillingPeriod.Month, BillingPeriod.Year, false)]
    public async Task AnInvoiceForAnotherPeriod_GrantsThePeriodItWasPricedFor(BillingPeriod rowPeriod, BillingPeriod invoiced, bool active)
    {
        var subscription = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, rowPeriod, Now.AddDays(-1), TimeSpan.FromDays(14));
        var heldUntil = subscription.TrialEndsAt!.Value;
        if (active)
        {
            heldUntil = Now.AddDays(5);
            subscription.Activate(Now.AddDays(-1), heldUntil);
        }

        var subs = new FakeSubscriptionRepository(subscription);
        var audit = new OperatorAuditTrail(new RecordingOperatorAuditRepository());
        var terms = new AcceptedTermsEdition[] { };
        var invoiceId = await new IssueSubscriptionInvoiceHandler(subs, new NoTermsResolver(), audit).HandleAsync(
            new IssueSubscriptionInvoiceCommand(Subject, invoiced, "INV-P", terms, TestOperator.Context), Now, CancellationToken.None);

        await new ConfirmSubscriptionInvoiceSettlementHandler(subs, audit).HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, invoiceId, "owner@flowos.in.ua", TestOperator.Context, "paid per bank statement"), Now, CancellationToken.None);

        Assert.Equal(invoiced, Assert.Single(subscription.Invoices).Period);
        Assert.Equal(heldUntil.AddMonths(invoiced.Months()), subscription.CurrentPeriodEndsAt);
        Assert.Equal(invoiced, subscription.Period);
    }

    // An existing subscription never asks for the terms in force.
    private sealed class NoTermsResolver : IAcceptedTermsResolver
    {
        public Task<IReadOnlyList<AcceptedLegalDocument>> ResolveInForceAsync(CancellationToken cancellationToken)
            => throw new InvalidOperationException("test.terms_not_expected");
    }
}

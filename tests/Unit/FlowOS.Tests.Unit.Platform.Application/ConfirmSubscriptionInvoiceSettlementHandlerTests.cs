// SPDX-License-Identifier: Apache-2.0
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
        var handler = new ConfirmSubscriptionInvoiceSettlementHandler(subs);

        await handler.HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, invoiceId, "owner@flowos.in.ua"), Now, CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        Assert.True(subscription.CurrentPeriodEndsAt >= Now.AddMonths(1).AddMinutes(-1));
        Assert.Equal(SubscriptionInvoiceStatus.Confirmed, Assert.Single(subscription.Invoices).Status);
        Assert.Equal(1, subs.SaveCount);
    }

    [Fact]
    public async Task ConfirmingARenewalInvoice_OnAnActiveSubscription_Renews_NotActivatesAgain()
    {
        var subscription = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-60), TimeSpan.FromDays(14));
        subscription.Activate(Now.AddDays(-30), Now.AddDays(1));
        var invoiceId = subscription.IssueInvoice("INV-RENEW", 150000, Now);
        var subs = new FakeSubscriptionRepository(subscription);
        var handler = new ConfirmSubscriptionInvoiceSettlementHandler(subs);
        subscription.ClearDomainEvents();

        await handler.HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, invoiceId, "owner@flowos.in.ua"), Now, CancellationToken.None);

        Assert.Equal(SubscriptionStatus.Active, subscription.Status);
        Assert.Single(subscription.DomainEvents.OfType<SubscriptionRenewed>());
        Assert.Empty(subscription.DomainEvents.OfType<SubscriptionActivated>());
    }

    // DoD: "повторное подтверждение не удлиняет период дважды".
    [Fact]
    public async Task ARepeatConfirmation_IsRefused_AndDoesNotAdvanceThePeriodAgain()
    {
        var subscription = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-1), TimeSpan.FromDays(14));
        var invoiceId = subscription.IssueInvoice("INV-1", 150000, Now.AddDays(-1));
        var subs = new FakeSubscriptionRepository(subscription);
        var handler = new ConfirmSubscriptionInvoiceSettlementHandler(subs);

        await handler.HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, invoiceId, "owner@flowos.in.ua"), Now, CancellationToken.None);
        var periodEndAfterFirstConfirm = subscription.CurrentPeriodEndsAt;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, invoiceId, "owner@flowos.in.ua"), Now.AddDays(1), CancellationToken.None));

        Assert.Equal("platform.subscription.invoice_already_confirmed", ex.Message);
        Assert.Equal(periodEndAfterFirstConfirm, subscription.CurrentPeriodEndsAt);
        Assert.Equal(1, subs.SaveCount); // the second, refused call never reached SaveChanges
    }

    [Fact]
    public async Task ASubjectWithNoSubscription_Throws()
    {
        var subs = new FakeSubscriptionRepository();
        var handler = new ConfirmSubscriptionInvoiceSettlementHandler(subs);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ConfirmSubscriptionInvoiceSettlementCommand(Subject, SubscriptionInvoiceId.New(), "owner@flowos.in.ua"), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.not_found", ex.Message);
    }
}

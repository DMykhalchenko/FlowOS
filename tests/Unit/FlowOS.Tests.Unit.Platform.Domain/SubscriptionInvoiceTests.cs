// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// #5163 — the no-acquirer, bank-transfer settlement path (ADR-0020). Every test here is about the
// invariants the task's DoD names explicitly: an unconfirmed invoice grants no Pro, a repeat confirmation
// does not extend the period twice, and activation goes through the SAME door the acquirer uses.
public sealed class SubscriptionInvoiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 6, 12, 0, 0, TimeSpan.Zero);

    private static Subscription ATrialingSubscription() => Subscription.StartTrial(
        SubscriptionSubject.Studio(TenantId.New()), SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));

    [Fact]
    public void IssueInvoice_RecordsAnIssuedInvoice_AndRaisesTheEvent()
    {
        var subscription = ATrialingSubscription();

        var invoiceId = subscription.IssueInvoice("INV-1", 150000, Now);

        var invoice = Assert.Single(subscription.Invoices);
        Assert.Equal(invoiceId, invoice.Id);
        Assert.Equal("INV-1", invoice.Reference);
        Assert.Equal(150000, invoice.AmountKopecks);
        Assert.Equal(SubscriptionInvoiceStatus.Issued, invoice.Status);

        var raised = Assert.Single(subscription.DomainEvents.OfType<SubscriptionInvoiceIssued>());
        Assert.Equal(subscription.Id, raised.SubscriptionId);
        Assert.Equal(invoiceId, raised.InvoiceId);
        Assert.Equal(150000, raised.AmountKopecks);
    }

    // DoD: "неподтверждённый счёт не даёт Pro" — issuing an invoice must not, on its own, touch Status.
    [Fact]
    public void AnUnconfirmedInvoice_GrantsNoProBeyondWhatTheTrialAlreadyGranted()
    {
        var subscription = ATrialingSubscription();
        var beforeIssue = subscription.GrantsPro(Now);

        subscription.IssueInvoice("INV-1", 150000, Now);

        Assert.Equal(SubscriptionStatus.Trialing, subscription.Status);
        Assert.Equal(beforeIssue, subscription.GrantsPro(Now));
        // Specifically: once the trial itself has lapsed, an unconfirmed invoice does not keep it alive.
        Assert.False(subscription.GrantsPro(Now.AddDays(15)));
    }

    [Fact]
    public void IssueInvoice_RefusesASecondOpenInvoice_WhileOneIsStillIssued()
    {
        var subscription = ATrialingSubscription();
        subscription.IssueInvoice("INV-1", 150000, Now);

        var error = Assert.Throws<InvalidOperationException>(
            () => subscription.IssueInvoice("INV-2", 150000, Now));

        Assert.Equal("platform.subscription.invoice_already_open", error.Message);
    }

    [Fact]
    public void IssueInvoice_RefusesABlankReference()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => ATrialingSubscription().IssueInvoice("  ", 150000, Now));

        Assert.Equal("platform.subscription.invoice_reference_required", error.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void IssueInvoice_RefusesANonPositiveAmount(long amount)
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => ATrialingSubscription().IssueInvoice("INV-1", amount, Now));

        Assert.Equal("platform.subscription.invoice_amount_invalid", error.Message);
    }

    [Fact]
    public void ConfirmInvoiceSettlement_MarksTheInvoiceConfirmed_WithWhoAndWhen()
    {
        var subscription = ATrialingSubscription();
        var invoiceId = subscription.IssueInvoice("INV-1", 150000, Now);
        var confirmedAt = Now.AddDays(2);

        subscription.ConfirmInvoiceSettlement(invoiceId, "owner@flowos.in.ua", confirmedAt);

        var invoice = Assert.Single(subscription.Invoices);
        Assert.Equal(SubscriptionInvoiceStatus.Confirmed, invoice.Status);
        Assert.Equal("owner@flowos.in.ua", invoice.ConfirmedBy);
        Assert.Equal(confirmedAt, invoice.ConfirmedAt);

        var raised = Assert.Single(subscription.DomainEvents.OfType<SubscriptionInvoiceSettlementConfirmed>());
        Assert.Equal(invoiceId, raised.InvoiceId);
        Assert.Equal("owner@flowos.in.ua", raised.ConfirmedBy);
    }

    // DoD: "повторное подтверждение не удлиняет период дважды" — the invoice's own guard fires before any
    // period-advancing call, so a double-submit can never reach Activate/Renew a second time.
    [Fact]
    public void ConfirmInvoiceSettlement_RefusesARepeatConfirmation()
    {
        var subscription = ATrialingSubscription();
        var invoiceId = subscription.IssueInvoice("INV-1", 150000, Now);
        subscription.ConfirmInvoiceSettlement(invoiceId, "owner@flowos.in.ua", Now.AddDays(1));

        var error = Assert.Throws<InvalidOperationException>(
            () => subscription.ConfirmInvoiceSettlement(invoiceId, "owner@flowos.in.ua", Now.AddDays(2)));

        Assert.Equal("platform.subscription.invoice_already_confirmed", error.Message);
        Assert.Equal(Now.AddDays(1), Assert.Single(subscription.Invoices).ConfirmedAt);
    }

    [Fact]
    public void ConfirmInvoiceSettlement_RefusesAnUnknownInvoiceId()
    {
        var subscription = ATrialingSubscription();

        var error = Assert.Throws<InvalidOperationException>(
            () => subscription.ConfirmInvoiceSettlement(SubscriptionInvoiceId.New(), "owner@flowos.in.ua", Now));

        Assert.Equal("platform.subscription.invoice_not_found", error.Message);
    }

    [Fact]
    public void ConfirmInvoiceSettlement_RefusesABlankConfirmer()
    {
        var subscription = ATrialingSubscription();
        var invoiceId = subscription.IssueInvoice("INV-1", 150000, Now);

        var error = Assert.Throws<InvalidOperationException>(
            () => subscription.ConfirmInvoiceSettlement(invoiceId, " ", Now));

        Assert.Equal("platform.subscription.invoice_confirmer_required", error.Message);
    }

    // DoD: "активация идёт через ту же дверь, что и у эквайера" — ConfirmInvoiceSettlement itself never
    // advances Status; the caller drives Activate/Renew exactly as ReconcileBillingWebhookHandler does.
    [Fact]
    public void ConfirmInvoiceSettlement_OnItsOwn_NeverAdvancesSubscriptionStatus()
    {
        var subscription = ATrialingSubscription();
        var invoiceId = subscription.IssueInvoice("INV-1", 150000, Now);

        subscription.ConfirmInvoiceSettlement(invoiceId, "owner@flowos.in.ua", Now.AddDays(1));

        Assert.Equal(SubscriptionStatus.Trialing, subscription.Status);
        Assert.Null(subscription.CurrentPeriodEndsAt);
    }
}

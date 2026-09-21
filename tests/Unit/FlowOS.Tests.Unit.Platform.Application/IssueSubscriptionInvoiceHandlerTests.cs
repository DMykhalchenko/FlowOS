// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #5163 — the no-acquirer, bank-transfer settlement path (ADR-0020). Issuing an invoice must either start
// a new subscription (with the same #4890 terms-acceptance discipline as the acquirer purchase) or attach
// a renewal invoice to an existing one, never both at once and never bypassing the acceptance check.
public sealed class IssueSubscriptionInvoiceHandlerTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
    private static readonly DateTimeOffset Now = new(2026, 9, 6, 12, 0, 0, TimeSpan.Zero);

    private static readonly AcceptedLegalDocument Offer = AcceptedLegalDocument.Create(
        AcceptedLegalDocumentKind.PublicOffer, Guid.NewGuid(), 3, new DateTimeOffset(2026, 8, 29, 0, 0, 0, TimeSpan.Zero));

    private static readonly AcceptedLegalDocument RefundPolicy = AcceptedLegalDocument.Create(
        AcceptedLegalDocumentKind.RefundPolicy, Guid.NewGuid(), 1, new DateTimeOffset(2026, 8, 3, 0, 0, 0, TimeSpan.Zero));

    private static readonly IReadOnlyList<AcceptedTermsEdition> Shown =
    [
        new(AcceptedLegalDocumentKind.PublicOffer, 3),
        new(AcceptedLegalDocumentKind.RefundPolicy, 1),
    ];

    private static IssueSubscriptionInvoiceHandler Handler(FakeSubscriptionRepository subs, IAcceptedTermsResolver? terms = null)
        => new(subs, terms ?? new StubAcceptedTermsResolver(Offer, RefundPolicy), new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

    [Fact]
    public async Task NoExistingSubscription_CreatesATrialingSubscription_AndAnOpenInvoice_PricedForTheStudioRate()
    {
        var subs = new FakeSubscriptionRepository();
        var handler = Handler(subs);

        var invoiceId = await handler.HandleAsync(
            new IssueSubscriptionInvoiceCommand(Subject, BillingPeriod.SixMonth, "INV-1", Shown, TestOperator.Context), Now, CancellationToken.None);

        var stored = Assert.Single(subs.Stored);
        Assert.Equal(SubscriptionStatus.Trialing, stored.Status);
        var invoice = Assert.Single(stored.Invoices);
        Assert.Equal(invoiceId, invoice.Id);
        Assert.Equal("INV-1", invoice.Reference);
        Assert.Equal(Money.FromUah(8100).Kopecks, invoice.AmountKopecks); // #4537 Studio SixMonth rate
        Assert.Equal(SubscriptionInvoiceStatus.Issued, invoice.Status);
        Assert.Equal(1, subs.SaveCount);
    }

    // #4890 — the same evidence discipline as the acquirer purchase: the row must record what was accepted.
    [Fact]
    public async Task NoExistingSubscription_RecordsTheAcceptedTerms_UnderTheInvoiceReference()
    {
        var subs = new FakeSubscriptionRepository();
        var handler = Handler(subs);

        await handler.HandleAsync(
            new IssueSubscriptionInvoiceCommand(Subject, BillingPeriod.Month, "INV-1", Shown, TestOperator.Context), Now, CancellationToken.None);

        var stored = Assert.Single(subs.Stored);
        Assert.Equal(Now, stored.TermsAcceptedAt);
        Assert.Equal("INV-1", stored.TermsAcceptanceOrderId);
        Assert.Equal(
            [AcceptedLegalDocumentKind.PublicOffer, AcceptedLegalDocumentKind.RefundPolicy],
            stored.AcceptedTerms.Select(d => d.Kind));
    }

    [Fact]
    public async Task NoPublishedOffer_RefusesTheInvoice_AndCreatesNothing()
    {
        var subs = new FakeSubscriptionRepository();
        var handler = Handler(subs, new StubAcceptedTermsResolver());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new IssueSubscriptionInvoiceCommand(Subject, BillingPeriod.Month, "INV-1", Shown, TestOperator.Context), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.terms_not_published", ex.Message);
        Assert.Empty(subs.Stored);
        Assert.Equal(0, subs.SaveCount);
    }

    [Fact]
    public async Task ACheckoutShowingASupersededEdition_IsRefused_AndRecordsNothing()
    {
        var subs = new FakeSubscriptionRepository();
        var handler = Handler(subs);
        IReadOnlyList<AcceptedTermsEdition> stale = [new(AcceptedLegalDocumentKind.PublicOffer, 2), new(AcceptedLegalDocumentKind.RefundPolicy, 1)];

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new IssueSubscriptionInvoiceCommand(Subject, BillingPeriod.Month, "INV-1", stale, TestOperator.Context), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.terms_changed", ex.Message);
        Assert.Empty(subs.Stored);
    }

    // A renewal invoice against an existing subscription must not re-run the acceptance flow — same rule
    // as the acquirer's own token-charge renewal.
    [Fact]
    public async Task AnExistingSubscription_GetsARenewalInvoice_WithNoReacceptance()
    {
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-40), TimeSpan.FromDays(14));
        existing.RecordTermsAcceptance([Offer, RefundPolicy], "order-original", Now.AddDays(-40));
        existing.Activate(Now.AddDays(-30), Now.AddDays(-1)); // now past-due-eligible / just needs renewing
        var subs = new FakeSubscriptionRepository(existing);
        var handler = Handler(subs, new StubAcceptedTermsResolver()); // no terms published — must not be consulted

        var invoiceId = await handler.HandleAsync(
            new IssueSubscriptionInvoiceCommand(Subject, BillingPeriod.Month, "INV-RENEW-1", Shown, TestOperator.Context), Now, CancellationToken.None);

        Assert.Single(subs.Stored); // no second row created
        var invoice = Assert.Single(existing.Invoices);
        Assert.Equal(invoiceId, invoice.Id);
        Assert.Equal("order-original", existing.TermsAcceptanceOrderId); // untouched
    }

    [Fact]
    public async Task AnExistingSubscriptionWithAnOpenInvoice_RefusesASecondOne()
    {
        var existing = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now.AddDays(-10), TimeSpan.FromDays(14));
        existing.IssueInvoice("INV-1", 150000, Now.AddDays(-5));
        var subs = new FakeSubscriptionRepository(existing);
        var handler = Handler(subs);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new IssueSubscriptionInvoiceCommand(Subject, BillingPeriod.Month, "INV-2", Shown, TestOperator.Context), Now, CancellationToken.None));

        Assert.Equal("platform.subscription.invoice_already_open", ex.Message);
        Assert.Single(existing.Invoices);
    }

    private sealed class StubAcceptedTermsResolver(params AcceptedLegalDocument[] documents) : IAcceptedTermsResolver
    {
        public Task<IReadOnlyList<AcceptedLegalDocument>> ResolveInForceAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<AcceptedLegalDocument>>(documents);
    }
}

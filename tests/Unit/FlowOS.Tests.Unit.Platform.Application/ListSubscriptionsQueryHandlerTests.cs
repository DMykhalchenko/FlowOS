// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #4571 — the operator ledger behind the comp surface.
public sealed class ListSubscriptionsQueryHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ProjectsTheDiscountAndTheSubject_ForBothSubjectKinds()
    {
        var studio = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
        var practitioner = SubscriptionSubject.Practitioner(new PlatformActorId(Guid.NewGuid()));
        var comped = Subscription.StartTrial(studio, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        comped.GrantDiscount(100, "related party", null, Now);
        var plain = Subscription.StartTrial(practitioner, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));

        var handler = new ListSubscriptionsQueryHandler(new FakeSubscriptionRepository(comped, plain));

        var rows = (await handler.HandleAsync(new ListSubscriptionsQuery(), CancellationToken.None)).Items;

        var studioRow = rows.Single(r => r.SubjectKind == SubscriptionSubjectKind.Studio);
        Assert.Equal(studio.Id, studioRow.SubjectId);
        Assert.Equal(100, studioRow.DiscountPercentOff);
        Assert.Equal("related party", studioRow.DiscountReason);
        Assert.Null(studioRow.DiscountRemainingPeriods);

        // The undiscounted subject is IN the ledger, not filtered out of it: it is the row an operator
        // comes here to grant a comp to.
        var practitionerRow = rows.Single(r => r.SubjectKind == SubscriptionSubjectKind.Practitioner);
        Assert.Null(practitionerRow.DiscountPercentOff);
        Assert.Equal(SubscriptionStatus.Trialing, practitionerRow.Status);
    }

    [Fact]
    public async Task APeriodLimitedDiscount_CarriesItsRemainingCount()
    {
        var subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
        var sub = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        sub.GrantDiscount(50, "promo", 3, Now);

        var handler = new ListSubscriptionsQueryHandler(new FakeSubscriptionRepository(sub));

        var row = Assert.Single((await handler.HandleAsync(new ListSubscriptionsQuery(), CancellationToken.None)).Items);
        Assert.Equal(50, row.DiscountPercentOff);
        Assert.Equal(3, row.DiscountRemainingPeriods);
    }

    // #4917 — the operator's read of #4890's evidence.
    [Fact]
    public async Task AnAcceptedSubscription_CarriesItsEvidence_AndAGrandfatheredOneCarriesNone()
    {
        var accepted = Subscription.StartTrial(
            SubscriptionSubject.Studio(new TenantId(Guid.NewGuid())), SubscriptionPlan.Pro,
            BillingPeriod.Month, Now, TimeSpan.FromDays(1));
        var docs = new[] { AcceptedLegalDocument.Create(AcceptedLegalDocumentKind.PublicOffer, Guid.NewGuid(), 3, Now) };
        accepted.RecordTermsAcceptance(docs, "CAP-3F81A2", Now);

        var grandfathered = Subscription.StartTrial(
            SubscriptionSubject.Practitioner(new PlatformActorId(Guid.NewGuid())), SubscriptionPlan.Pro,
            BillingPeriod.Month, Now, TimeSpan.FromDays(14));

        var handler = new ListSubscriptionsQueryHandler(new FakeSubscriptionRepository(accepted, grandfathered));
        var rows = (await handler.HandleAsync(new ListSubscriptionsQuery(), CancellationToken.None)).Items;

        var acceptedRow = rows.Single(r => r.SubjectKind == SubscriptionSubjectKind.Studio);
        Assert.Equal(3, Assert.Single(acceptedRow.AcceptedTerms).Version);
        Assert.Equal(Now, acceptedRow.TermsAcceptedAt);
        Assert.Equal("CAP-3F81A2", acceptedRow.TermsAcceptanceOrderId);

        var grandfatheredRow = rows.Single(r => r.SubjectKind == SubscriptionSubjectKind.Practitioner);
        Assert.Empty(grandfatheredRow.AcceptedTerms);
        Assert.Null(grandfatheredRow.TermsAcceptedAt);
        Assert.Null(grandfatheredRow.TermsAcceptanceOrderId);
    }

    // #5202 — the operator's read of a pending bank-transfer invoice (#5163).
    [Fact]
    public async Task ASubscriptionWithAnOpenInvoice_CarriesIt_AndOneWithNoneCarriesNull()
    {
        var withInvoice = Subscription.StartTrial(
            SubscriptionSubject.Studio(new TenantId(Guid.NewGuid())), SubscriptionPlan.Pro,
            BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        var invoiceId = withInvoice.IssueInvoice("INV-2026-04", 480000, Now);

        var withoutInvoice = Subscription.StartTrial(
            SubscriptionSubject.Practitioner(new PlatformActorId(Guid.NewGuid())), SubscriptionPlan.Pro,
            BillingPeriod.Month, Now, TimeSpan.FromDays(14));

        var handler = new ListSubscriptionsQueryHandler(new FakeSubscriptionRepository(withInvoice, withoutInvoice));
        var rows = (await handler.HandleAsync(new ListSubscriptionsQuery(), CancellationToken.None)).Items;

        var invoicedRow = rows.Single(r => r.SubjectKind == SubscriptionSubjectKind.Studio);
        Assert.Equal(invoiceId, invoicedRow.PendingInvoiceId);
        Assert.Equal("INV-2026-04", invoicedRow.PendingInvoiceReference);
        Assert.Equal(480000, invoicedRow.PendingInvoiceAmountKopecks);

        var plainRow = rows.Single(r => r.SubjectKind == SubscriptionSubjectKind.Practitioner);
        Assert.Null(plainRow.PendingInvoiceId);
        Assert.Null(plainRow.PendingInvoiceReference);
        Assert.Null(plainRow.PendingInvoiceAmountKopecks);
    }

    // A CONFIRMED invoice is settled, not pending — it must not still read as "awaiting confirmation".
    [Fact]
    public async Task AConfirmedInvoice_IsNotReportedAsPending()
    {
        var subscription = Subscription.StartTrial(
            SubscriptionSubject.Studio(new TenantId(Guid.NewGuid())), SubscriptionPlan.Pro,
            BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        var invoiceId = subscription.IssueInvoice("INV-2026-04", 480000, Now);
        subscription.ConfirmInvoiceSettlement(invoiceId, "danylo@example.com", Now);

        var handler = new ListSubscriptionsQueryHandler(new FakeSubscriptionRepository(subscription));
        var row = Assert.Single((await handler.HandleAsync(new ListSubscriptionsQuery(), CancellationToken.None)).Items);

        Assert.Null(row.PendingInvoiceId);
    }

    [Fact]
    public async Task AnEmptyPlatform_ReturnsAnEmptyLedger_NotAFailure()
    {
        var handler = new ListSubscriptionsQueryHandler(new FakeSubscriptionRepository());

        var ledger = await handler.HandleAsync(new ListSubscriptionsQuery(), CancellationToken.None);
        Assert.Empty(ledger.Items);
        Assert.False(ledger.Truncated);
    }

    /// <summary>
    /// The bound drops the oldest-STARTED rows — where a long-standing partner comp lives — so the ledger
    /// must SAY it was cut rather than let the page report the truncated count as the total.
    /// </summary>
    [Fact]
    public async Task ALedgerLongerThanTheBound_ReportsThatItWasCut()
    {
        var many = Enumerable.Range(0, 205)
            .Select(i => Subscription.StartTrial(
                SubscriptionSubject.Studio(new TenantId(Guid.NewGuid())), SubscriptionPlan.Pro,
                BillingPeriod.Month, Now.AddDays(-i), TimeSpan.FromDays(14)))
            .ToArray();

        var handler = new ListSubscriptionsQueryHandler(new FakeSubscriptionRepository(many));

        var ledger = await handler.HandleAsync(new ListSubscriptionsQuery(), CancellationToken.None);
        Assert.Equal(200, ledger.Items.Count);
        Assert.True(ledger.Truncated);
    }

    [Fact]
    public async Task ALedgerExactlyAtTheBound_IsNotReportedAsCut()
    {
        var exactly = Enumerable.Range(0, 200)
            .Select(i => Subscription.StartTrial(
                SubscriptionSubject.Studio(new TenantId(Guid.NewGuid())), SubscriptionPlan.Pro,
                BillingPeriod.Month, Now.AddDays(-i), TimeSpan.FromDays(14)))
            .ToArray();

        var handler = new ListSubscriptionsQueryHandler(new FakeSubscriptionRepository(exactly));

        var ledger = await handler.HandleAsync(new ListSubscriptionsQuery(), CancellationToken.None);
        Assert.Equal(200, ledger.Items.Count);
        Assert.False(ledger.Truncated);
    }
}

using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// #4890 — the evidence that a contract was concluded: which editions the buyer accepted, when, and under
// which payment. Every test here is about the record surviving, not about the lifecycle.
public sealed class SubscriptionAcceptedTermsTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset EffectiveFrom = new(2026, 8, 29, 0, 0, 0, TimeSpan.Zero);

    private static Subscription APurchase() => Subscription.StartTrial(
        SubscriptionSubject.Studio(TenantId.New()), SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(1));

    private static AcceptedLegalDocument Offer(int version = 3) =>
        AcceptedLegalDocument.Create(AcceptedLegalDocumentKind.PublicOffer, Guid.NewGuid(), version, EffectiveFrom);

    private static AcceptedLegalDocument RefundPolicy() =>
        AcceptedLegalDocument.Create(AcceptedLegalDocumentKind.RefundPolicy, Guid.NewGuid(), 1, EffectiveFrom);

    [Fact]
    public void RecordTermsAcceptance_StoresEveryDocument_TheMoment_AndTheOrderItSettlesUnder()
    {
        var subscription = APurchase();
        var offer = Offer();

        subscription.RecordTermsAcceptance([offer, RefundPolicy()], "order-1", Now);

        Assert.Equal(Now, subscription.TermsAcceptedAt);
        Assert.Equal("order-1", subscription.TermsAcceptanceOrderId);
        Assert.Equal(2, subscription.AcceptedTerms.Count);
        var recorded = Assert.Single(subscription.AcceptedTerms, d => d.Kind == AcceptedLegalDocumentKind.PublicOffer);
        Assert.Equal(offer.DocumentId, recorded.DocumentId);
        Assert.Equal(3, recorded.Version);
        Assert.Equal(EffectiveFrom, recorded.EffectiveFrom);
    }

    [Fact]
    public void RecordTermsAcceptance_RaisesTermsAccepted_CarryingTheDocumentsAndTheOrder()
    {
        var subscription = APurchase();

        subscription.RecordTermsAcceptance([Offer()], "order-1", Now);

        var accepted = Assert.Single(subscription.DomainEvents.OfType<SubscriptionTermsAccepted>());
        Assert.Equal(subscription.Id, accepted.SubscriptionId);
        Assert.Equal("order-1", accepted.OrderId);
        Assert.Equal(Now, accepted.AcceptedAt);
        Assert.Equal(AcceptedLegalDocumentKind.PublicOffer, Assert.Single(accepted.Documents).Kind);
    }

    // #5364 — the resubscribe decision, asserted from the side that matters: the FIRST buyer's evidence.
    // A subject who lapses and comes back may accept a newer edition, and this used to be refused outright
    // (`terms_already_accepted`) precisely so that whoever built the resubscribe path had to choose between
    // overwriting the first record and keeping both. Keeping both is the choice: the second acceptance is
    // appended under its own order, the scalars name the current contract, and edition 2 is still there.
    [Fact]
    public void RecordTermsAcceptance_UnderANewOrder_AppendsTheSecondContract_WithoutLosingTheFirst()
    {
        var subscription = APurchase();
        subscription.RecordTermsAcceptance([Offer(2)], "order-1", Now);

        subscription.RecordTermsAcceptance([Offer(3)], "order-2", Now.AddDays(1));

        Assert.Equal([2, 3], subscription.AcceptedTerms.Select(d => d.Version).Order());
        Assert.Equal("order-1", Assert.Single(subscription.AcceptedTerms, d => d.Version == 2).AcceptanceOrderId);
        Assert.Equal(Now, Assert.Single(subscription.AcceptedTerms, d => d.Version == 2).AcceptedAt);

        // The scalars move forward to the contract in force, and CurrentAcceptedTerms answers with THAT
        // one alone — the whole reason the history can grow without making "which offer governs" ambiguous.
        Assert.Equal("order-2", subscription.TermsAcceptanceOrderId);
        Assert.Equal(Now.AddDays(1), subscription.TermsAcceptedAt);
        Assert.Equal(3, Assert.Single(subscription.CurrentAcceptedTerms).Version);
    }

    // Still refused under the SAME order: that is one contract recorded twice, and the second write could
    // only disagree with the first.
    [Fact]
    public void RecordTermsAcceptance_UnderTheSameOrder_IsRefused_RatherThanRecordedTwice()
    {
        var subscription = APurchase();
        subscription.RecordTermsAcceptance([Offer(2)], "order-1", Now);

        var error = Assert.Throws<InvalidOperationException>(
            () => subscription.RecordTermsAcceptance([Offer(3)], "order-1", Now.AddDays(1)));

        Assert.Equal("platform.subscription.terms_already_accepted", error.Message);
        Assert.Equal(2, Assert.Single(subscription.AcceptedTerms).Version);
    }

    [Fact]
    public void RecordTermsAcceptance_RefusesAnEmptySet()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => APurchase().RecordTermsAcceptance([], "order-1", Now));

        Assert.Equal("platform.subscription.accepted_terms_required", error.Message);
    }

    // Two editions of the same instrument would make "which offer did they accept" a list to disambiguate
    // instead of an answer.
    [Fact]
    public void RecordTermsAcceptance_RefusesTwoEditionsOfTheSameKind()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => APurchase().RecordTermsAcceptance([Offer(2), Offer(3)], "order-1", Now));

        Assert.Equal("platform.subscription.accepted_terms_duplicate_kind", error.Message);
    }

    [Fact]
    public void RecordTermsAcceptance_RefusesAnAcceptanceWithNoOrderToSettleUnder()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => APurchase().RecordTermsAcceptance([Offer()], "  ", Now));

        Assert.Equal("platform.subscription.charge_order_required", error.Message);
    }

    // A subscription created by a path that is not a purchase (the grandfather backfill, an operator trial)
    // legitimately has no acceptance. That absence must read as absent, not as a zero-valued record.
    [Fact]
    public void ASubscriptionThatWasNeverPurchased_CarriesNoAcceptance()
    {
        var subscription = APurchase();

        Assert.Null(subscription.TermsAcceptedAt);
        Assert.Null(subscription.TermsAcceptanceOrderId);
        Assert.Empty(subscription.AcceptedTerms);
    }

    [Fact]
    public void AcceptedLegalDocument_RefusesAnUnidentifiedDocument()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => AcceptedLegalDocument.Create(AcceptedLegalDocumentKind.PublicOffer, Guid.Empty, 1, EffectiveFrom));

        Assert.Equal("platform.subscription.accepted_document_id_required", error.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AcceptedLegalDocument_RefusesAVersionThatCannotBeOrdered(int version)
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => AcceptedLegalDocument.Create(AcceptedLegalDocumentKind.PublicOffer, Guid.NewGuid(), version, EffectiveFrom));

        Assert.Equal("platform.subscription.accepted_document_version_invalid", error.Message);
    }
}

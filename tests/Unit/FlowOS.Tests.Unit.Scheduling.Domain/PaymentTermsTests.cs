// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// DEC-250 (#7423) — a slot carries payment terms (timing + trial offer); the trial percent is bounded 1–99;
// the terms lock once the class has its first booking. These tests pin the VO validation, the create/draft
// carry, and the lock (including the no-op-resubmit that must stay silent even on a booked class).
public sealed class PaymentTermsTests
{
    private static readonly HallId Space = HallId.New();

    private static TimeRange ValidRange() =>
        new(DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2));

    private static ScheduleSlot ASlot(PaymentTerms? terms = null) =>
        ScheduleSlot.Create(TenantId.New(), "Morning Yoga", ValidRange(), 10, "Hatha", Space, priceKopecks: 35000, paymentTerms: terms);   // priced: an offer needs a price to take it from

    [Fact]
    public void ANewSlot_HasTheDefaultTerms_OnSiteAndNoTrial()
    {
        var slot = ASlot();

        Assert.Equal(PaymentTerms.Default, slot.PaymentTerms);
        Assert.Equal(PaymentTiming.OnSite, slot.PaymentTerms.Timing);
        Assert.Equal(TrialOfferKind.None, slot.PaymentTerms.Trial().Kind);
    }

    [Fact]
    public void Create_CarriesTheGivenTerms()
    {
        var terms = PaymentTerms.Create(PaymentTiming.Prepay, TrialOffer.OfPercent(50));

        var slot = ASlot(terms);

        Assert.Equal(PaymentTiming.Prepay, slot.PaymentTerms.Timing);
        Assert.Equal(TrialOfferKind.Percent, slot.PaymentTerms.Trial().Kind);
        Assert.Equal((byte)50, slot.PaymentTerms.TrialPercent);
    }

    [Fact]
    public void CreateDraft_CarriesTheGivenTerms()
    {
        var terms = PaymentTerms.Create(PaymentTiming.Prepay, TrialOffer.Free);

        var slot = ScheduleSlot.CreateDraft(TenantId.New(), "Untitled", paymentTerms: terms);

        Assert.Equal(PaymentTiming.Prepay, slot.PaymentTerms.Timing);
        Assert.Equal(TrialOfferKind.Free, slot.PaymentTerms.Trial().Kind);
        Assert.Equal((byte)0, slot.PaymentTerms.TrialPercent);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(50)]
    [InlineData(99)]
    public void TrialPercent_InRange_IsAccepted(byte percent)
    {
        var offer = TrialOffer.OfPercent(percent);
        Assert.Equal(TrialOfferKind.Percent, offer.Kind);
        Assert.Equal(percent, offer.Percent);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void TrialPercent_OutOfRange_IsRefused(byte percent)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => TrialOffer.OfPercent(percent));
        Assert.Equal("schedule.trial_percent_out_of_range", ex.Message);
    }

    // A hand-built / rehydrated value that says Free/None but carries a non-zero percent is malformed; the
    // aggregate refuses it at creation rather than storing a trial that would charge a surprise discount.
    [Fact]
    public void Create_WithAMalformedTrial_IsRefused()
    {
        var malformed = new PaymentTerms(PaymentTiming.OnSite, TrialOfferKind.Free, 25);

        var ex = Assert.Throws<InvalidOperationException>(() => ASlot(malformed));

        Assert.Equal("schedule.trial_offer_malformed", ex.Message);
    }

    // A cast bogus Timing would otherwise round-trip through the string column as a number; EnsureValid
    // refuses it rather than storing an undefined enum value.
    [Fact]
    public void Create_WithAnUndefinedTiming_IsRefused()
    {
        var bogus = new PaymentTerms((PaymentTiming)99, TrialOfferKind.None, 0);

        var ex = Assert.Throws<InvalidOperationException>(() => ASlot(bogus));

        Assert.Equal("schedule.payment_timing_invalid", ex.Message);
    }

    [Fact]
    public void SetPaymentTerms_BeforeAnyBooking_ChangesTheTerms()
    {
        var slot = ASlot();
        var terms = PaymentTerms.Create(PaymentTiming.Prepay, TrialOffer.OfPercent(25));

        slot.SetPaymentTerms(terms, hasBookings: false);

        Assert.Equal(terms, slot.PaymentTerms);
    }

    [Fact]
    public void SetPaymentTerms_AfterTheFirstBooking_IsLocked()
    {
        var slot = ASlot();
        var terms = PaymentTerms.Create(PaymentTiming.Prepay, TrialOffer.OfPercent(25));

        var ex = Assert.Throws<InvalidOperationException>(() => slot.SetPaymentTerms(terms, hasBookings: true));

        Assert.Equal("schedule.payment_terms_locked", ex.Message);
        Assert.Equal(PaymentTerms.Default, slot.PaymentTerms);
    }

    // The edit form resubmits every field, so an unchanged resubmit of a booked class must stay silent — the
    // no-op guard runs BEFORE the lock, exactly as UpdateDetails/UpdateTimeRange do.
    [Fact]
    public void SetPaymentTerms_UnchangedResubmit_IsSilentEvenWithBookings()
    {
        var terms = PaymentTerms.Create(PaymentTiming.Prepay, TrialOffer.OfPercent(25));
        var slot = ASlot(terms);

        slot.SetPaymentTerms(terms, hasBookings: true);

        Assert.Equal(terms, slot.PaymentTerms);
    }

    [Fact]
    public void Trial_RoundTripsThroughTheStoredScalars()
    {
        var terms = PaymentTerms.Create(PaymentTiming.OnSite, TrialOffer.OfPercent(33));

        Assert.Equal(TrialOffer.OfPercent(33), terms.Trial());
    }

    // Owner 2026-10-21 (registry item 11): the first-lesson offer is a discount on a price; a class without one has nothing to take it from.
    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    public void Create_WithATrialOfferAndNoPrice_IsRefused(long? price)
    {
        var terms = PaymentTerms.Create(PaymentTiming.OnSite, TrialOffer.OfPercent(50));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), "Morning Yoga", ValidRange(), 10, "Hatha", Space, priceKopecks: price, paymentTerms: terms));

        Assert.Equal("scheduling.discount_on_free_class", ex.Message);
    }

    [Fact]
    public void Create_WithoutATrialOffer_OnAFreeClass_Passes()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Morning Yoga", ValidRange(), 10, "Hatha", Space, priceKopecks: 0);

        Assert.Equal(PaymentTerms.Default, slot.PaymentTerms);
    }

    // The rule is about the PAIR, so an edit is judged once, at its end (ConcludeEdit) — after both the price and the terms are applied, whichever came first.
    [Fact]
    public void ConcludeEdit_TrialOffer_OnAnAnnouncedFreeClass_IsRefused()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Morning Yoga", ValidRange(), 10, "Hatha", Space);
        slot.SetPaymentTerms(PaymentTerms.Create(PaymentTiming.OnSite, TrialOffer.Free), hasBookings: false);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.ConcludeEdit(DateTimeOffset.UtcNow));

        Assert.Equal("scheduling.discount_on_free_class", ex.Message);
    }

    [Fact]
    public void ConcludeEdit_PriceAwayAndOfferClearedInOneEdit_Passes()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Morning Yoga", ValidRange(), 10, "Hatha", Space, priceKopecks: 35000,
            paymentTerms: PaymentTerms.Create(PaymentTiming.OnSite, TrialOffer.OfPercent(50)));

        slot.UpdateDetails("Morning Yoga", "Hatha", Space, 10, null, null, null, null);
        slot.SetPaymentTerms(PaymentTerms.Default, hasBookings: false);

        slot.ConcludeEdit(DateTimeOffset.UtcNow);
        Assert.Null(slot.PriceKopecks);
    }
}

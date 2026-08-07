using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #3443 — the money half of every pay-key decision, in one member because two call sites ask it
// (EventDetailClient offers the key, InitiateBookingPaymentAsync acts on it) and a key that is offered
// and then refuses is worse than one never offered.
//
// The rows below are a truth table on purpose: the case that broke the product (#3414) is the one where
// the two inputs DISAGREE — a rescheduled booking owes nothing while carrying no settlement row of its own,
// so "is there a row under my key?" answered it exactly backwards.
public sealed class PaymentStatusViewTests
{
    private static PaymentStatusView View(long? outstanding, PaymentStatus? attemptUnderThisRef)
        => new(null, 25000, null, outstanding, attemptUnderThisRef);

    [Fact]
    public void NoOrderAtAll_CanOpenCheckout()
    {
        // Null outstanding is UNKNOWN, not zero: a booking that never reached checkout owes its full price
        // and only the caller knows what that is. Reading null as settled would withhold the pay key from
        // every unpaid booking in the product.
        Assert.True(View(null, attemptUnderThisRef: null).CanOpenCheckout);
    }

    [Fact]
    public void MoneyStillOwedAndTheKeyIsFree_CanOpenCheckout()
    {
        // The rescheduled-but-never-paid booking: the order travels with the student carrying a Pending row
        // under the OLD key, so the money is owed and nothing blocks a fresh checkout under the new one.
        Assert.True(View(25000, attemptUnderThisRef: null).CanOpenCheckout);
    }

    [Fact]
    public void SettledOrderWithNoRowUnderThisKey_CannotOpenCheckout()
    {
        // #3414 itself. Every settlement row on this order belongs to the booking this one replaced.
        Assert.False(View(0, attemptUnderThisRef: null).CanOpenCheckout);
    }

    [Fact]
    public void OverSettledOrder_CannotOpenCheckout()
    {
        // A comp recorded on top of a charge that then landed. Negative is not "nothing settled" — which is
        // why the test is `is null or > 0` and not `!= 0`.
        Assert.False(View(-5000, attemptUnderThisRef: null).CanOpenCheckout);
    }

    [Fact]
    public void AttemptAlreadyUnderThisKey_CannotOpenCheckout_EvenThoughMoneyIsOwed()
    {
        // GenerateLiqPayCheckoutHandler refuses a second checkout under the same provider reference
        // (payment.order_id_exists) whatever that row's status, so the key would exist and do nothing.
        Assert.False(View(25000, attemptUnderThisRef: PaymentStatus.Pending).CanOpenCheckout);
    }

    // #3637 — the regression rows. The bug was not that CanOpenCheckout answered wrongly above; it answers
    // exactly right. It was that OPENING was the only route anyone asked about, so the first abandoned
    // checkout stranded the booking for good — seat held, money owed, no way to pay on any surface.
    [Fact]
    public void PendingAttemptUnderThisKey_CanResume_AndSoCanPay()
    {
        // The stranded booking from the report: a checkout was opened, the student left the page, the row
        // sits Pending with nothing settled. Nothing has been consumed — hand that same checkout back.
        var view = View(25000, attemptUnderThisRef: PaymentStatus.Pending);
        Assert.True(view.CanResumeCheckout);
        Assert.True(view.CanPay);
    }

    [Fact]
    public void NoAttemptYet_CannotResume_ButCanStillPayByOpening()
    {
        // Resuming and opening are mutually exclusive by construction: one needs a row under this reference,
        // the other needs none. CanPay is what a surface asks so it never implements only half of them.
        var view = View(25000, attemptUnderThisRef: null);
        Assert.False(view.CanResumeCheckout);
        Assert.True(view.CanPay);
    }

    [Theory]
    [InlineData(PaymentStatus.Completed)]
    [InlineData(PaymentStatus.Accepted)]
    public void SettledAttempt_CannotPayAtAll(PaymentStatus status)
    {
        // Paid is paid. Note the outstanding balance is what actually decides this — the status is here to
        // show the two agree on the ordinary single-row case.
        var view = View(0, attemptUnderThisRef: status);
        Assert.False(view.CanResumeCheckout);
        Assert.False(view.CanPay);
    }

    [Fact]
    public void ExpiredAttempt_CannotResumeTheOldOne_ButCanPayByOpeningAFreshAttempt()
    {
        // #3655 — the bug this whole file exists to guard is right here. PaymentExpiryWorker flips a 24h-old
        // Pending row to Expired, and RESUMING that exact row stays refused: whether LiqPay honours a day-old
        // hosted checkout is a provider fact this repo cannot establish (unchanged from before #3655). But
        // CanPay must still be true, because GenerateLiqPayCheckoutHandler now mints a FRESH attempt with its
        // own provider reference once the most recent one is no longer Pending — so the booking is not
        // stranded, it is just recovered by opening, not resuming.
        var view = View(25000, attemptUnderThisRef: PaymentStatus.Expired);
        Assert.False(view.CanResumeCheckout);
        Assert.True(view.CanOpenCheckout);
        Assert.True(view.CanPay);
    }

    [Fact]
    public void PendingAttemptOnASettledOrder_CannotPay()
    {
        // The #3414 shape wearing the resume hat: a second attempt opened against an order the money already
        // covers. The balance refuses it, so resuming cannot become a route back into a double charge.
        var view = View(0, attemptUnderThisRef: PaymentStatus.Pending);
        Assert.False(view.CanResumeCheckout);
        Assert.False(view.CanPay);
    }
}

using FlowOS.Modules.Payments.Application.Queries;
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
    private static PaymentStatusView View(long? outstanding, bool attemptUnderThisRef)
        => new(null, 25000, null, outstanding, attemptUnderThisRef);

    [Fact]
    public void NoOrderAtAll_CanOpenCheckout()
    {
        // Null outstanding is UNKNOWN, not zero: a booking that never reached checkout owes its full price
        // and only the caller knows what that is. Reading null as settled would withhold the pay key from
        // every unpaid booking in the product.
        Assert.True(View(null, attemptUnderThisRef: false).CanOpenCheckout);
    }

    [Fact]
    public void MoneyStillOwedAndTheKeyIsFree_CanOpenCheckout()
    {
        // The rescheduled-but-never-paid booking: the order travels with the student carrying a Pending row
        // under the OLD key, so the money is owed and nothing blocks a fresh checkout under the new one.
        Assert.True(View(25000, attemptUnderThisRef: false).CanOpenCheckout);
    }

    [Fact]
    public void SettledOrderWithNoRowUnderThisKey_CannotOpenCheckout()
    {
        // #3414 itself. Every settlement row on this order belongs to the booking this one replaced.
        Assert.False(View(0, attemptUnderThisRef: false).CanOpenCheckout);
    }

    [Fact]
    public void OverSettledOrder_CannotOpenCheckout()
    {
        // A comp recorded on top of a charge that then landed. Negative is not "nothing settled" — which is
        // why the test is `is null or > 0` and not `!= 0`.
        Assert.False(View(-5000, attemptUnderThisRef: false).CanOpenCheckout);
    }

    [Fact]
    public void AttemptAlreadyUnderThisKey_CannotOpenCheckout_EvenThoughMoneyIsOwed()
    {
        // GenerateLiqPayCheckoutHandler refuses a second checkout under the same provider reference
        // (payment.order_id_exists) whatever that row's status, so the key would exist and do nothing.
        Assert.False(View(25000, attemptUnderThisRef: true).CanOpenCheckout);
    }
}

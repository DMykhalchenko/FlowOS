using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using Xunit;

namespace FlowOS.Tests.Component;

// #5622 owner ruling (2026-09-14) — четыре состояния: Оплачено / Очікує оплату / Абонемент / Повернено,
// and a free class gets no mark. BookingPaymentMarkClient.Resolve is the one place that turns a
// PaymentStatusView (Payments module) into a card-facing BookingPaymentMark; the Membership branch is
// handled a level up (see GetManyAsync — a membership seat never reaches this method at all).
public sealed class BookingPaymentMarkClientTests
{
    [Theory]
    [InlineData(PaymentStatus.Completed)]
    [InlineData(PaymentStatus.Accepted)]
    public void Resolve_SettledStatus_MapsToPaid(PaymentStatus status)
    {
        var view = new PaymentStatusView(status, 10000, null, 0, null);

        Assert.Equal(BookingPaymentMark.Paid, BookingPaymentMarkClient.Resolve(view));
    }

    [Fact]
    public void Resolve_Refunded_MapsToRefunded()
    {
        var view = new PaymentStatusView(PaymentStatus.Refunded, 10000, null, 0, null);

        Assert.Equal(BookingPaymentMark.Refunded, BookingPaymentMarkClient.Resolve(view));
    }

    // DEC-069 — the charge stays RefundOwed until a human settles it manually; the payer's own card
    // reads "getting money back" either way, so this maps with Refunded, not with AwaitingPayment.
    [Fact]
    public void Resolve_RefundOwed_MapsToRefunded_NotAwaitingPayment()
    {
        var view = new PaymentStatusView(PaymentStatus.RefundOwed, 10000, null, 10000, null);

        Assert.Equal(BookingPaymentMark.Refunded, BookingPaymentMarkClient.Resolve(view));
    }

    [Theory]
    [InlineData(PaymentStatus.Pending)]
    [InlineData(PaymentStatus.Expired)]
    [InlineData(PaymentStatus.Failed)]
    public void Resolve_UnsettledStatus_WithOutstandingDebt_MapsToAwaitingPayment(PaymentStatus status)
    {
        var view = new PaymentStatusView(status, 10000, null, 10000, null);

        Assert.Equal(BookingPaymentMark.AwaitingPayment, BookingPaymentMarkClient.Resolve(view));
    }

    // An attempt exists (e.g. a Failed one) but the ORDER itself shows nothing outstanding (over-settled,
    // or a retry already succeeded) — nothing is owed, so nothing should be asked for.
    [Fact]
    public void Resolve_UnsettledStatus_WithNoOutstandingDebt_MapsToNone()
    {
        var view = new PaymentStatusView(PaymentStatus.Failed, 10000, "provider_declined", 0, null);

        Assert.Equal(BookingPaymentMark.None, BookingPaymentMarkClient.Resolve(view));
    }

    // #3656 — OrderOnBookingConfirmedHandler provisions a ZERO-debt order for a free class too, so a
    // null Status with nothing outstanding reads the same as "nothing to say", never as a debt.
    [Fact]
    public void Resolve_NoSettlementRow_NoOutstandingDebt_MapsToNone()
    {
        var view = new PaymentStatusView(null, 0, null, 0, null);

        Assert.Equal(BookingPaymentMark.None, BookingPaymentMarkClient.Resolve(view));
    }

    // No order at all yet (the BookingConfirmed outbox event has not drained) — OutstandingKopecks is
    // null. PaymentStatusView.CanOpenCheckout deliberately reads null as "may be owed" for a caller
    // about to OFFER a pay key (its own doc comment); a passive display asserting «Очікує оплату» on
    // every fresh booking during that momentary gap would be a false positive on nearly every booking.
    // This mark asks the narrower HasOutstandingDebt question (only a NAMED debt, `> 0`) instead, same
    // as every other branch here — null reads as "nothing to say yet", not as a claim either way.
    [Fact]
    public void Resolve_NoOrderYet_ReadsAsNothingToSayYet_MapsToNone()
    {
        var view = new PaymentStatusView(null, 0, null, null, null);

        Assert.Equal(BookingPaymentMark.None, BookingPaymentMarkClient.Resolve(view));
    }

    // #11736 — a settled row is Paid for the payer's own card, but the owner's list says what is left: 100 of 300 paid reads as awaiting, with what came in and what is owed.
    [Fact]
    public void ResolveSeat_SettledRowWithMoneyStillOwed_IsAwaitingPaymentWithTheReceivedAndTheOwedSums()
    {
        var view = new PaymentStatusView(PaymentStatus.Completed, 10000, null, 20000, null, OrderAmountDueKopecks: 30000);

        var (mark, paid, owed) = BookingPaymentMarkClient.ResolveSeat(view);

        Assert.Equal(BookingPaymentMark.AwaitingPayment, mark);
        Assert.Equal(10000, paid);
        Assert.Equal(20000, owed);
    }

    // Two parts of 100 each: the last row says 100, what came in is the order's due less what is outstanding.
    [Fact]
    public void ResolveSeat_TwoPartsTaken_ReportsTheSumOfBoth()
    {
        var view = new PaymentStatusView(PaymentStatus.Completed, 10000, null, 10000, null, OrderAmountDueKopecks: 30000);

        var (_, paid, owed) = BookingPaymentMarkClient.ResolveSeat(view);

        Assert.Equal(20000, paid);
        Assert.Equal(10000, owed);
    }

    [Theory]
    [InlineData(0L, 30000L)]
    [InlineData(-5000L, 35000L)]
    public void ResolveSeat_PaidInFullOrOverSettled_StaysPaid_WithAllTheMoneyThatCameIn(long outstanding, long received)
    {
        var view = new PaymentStatusView(PaymentStatus.Completed, 30000, null, outstanding, null, OrderAmountDueKopecks: 30000);

        var (mark, paid, owed) = BookingPaymentMarkClient.ResolveSeat(view);

        Assert.Equal(BookingPaymentMark.Paid, mark);
        Assert.Equal(received, paid);
        Assert.Equal(0, owed);
    }

    // Found live (#11736): 100 ₴ taken, then the 200 ₴ rest — the last row says 200, the seat has paid 300.
    [Fact]
    public void ResolveSeat_TheRestTakenAfterAPart_ReportsTheWholePrice_NotTheLastPart()
    {
        var view = new PaymentStatusView(PaymentStatus.Completed, 20000, null, 0, null, OrderAmountDueKopecks: 30000);

        var (mark, paid, owed) = BookingPaymentMarkClient.ResolveSeat(view);

        Assert.Equal(BookingPaymentMark.Paid, mark);
        Assert.Equal(30000, paid);
        Assert.Equal(0, owed);
    }

    [Fact]
    public void ResolveSeat_NothingSettledYet_KeepsTheMarkOfResolve()
    {
        var view = new PaymentStatusView(null, 30000, null, 30000, null, OrderAmountDueKopecks: 30000);

        var (mark, _, owed) = BookingPaymentMarkClient.ResolveSeat(view);

        Assert.Equal(BookingPaymentMarkClient.Resolve(view), mark);
        Assert.Equal(0, owed);
    }

    // #12188 layer 4 (review of #12205) — the sum a seat with nothing settled owes is its order's outstanding sum (a first-visit 150 ₴ on a 350 ₴ class), what «Прийняти оплату» will take.
    [Fact]
    public void SeatDue_OfAnUnpaidSeat_IsItsOrdersOutstandingSum()
    {
        var view = new PaymentStatusView(null, 0, null, 15000, null, OrderAmountDueKopecks: 15000);

        Assert.Equal(BookingPaymentMark.AwaitingPayment, BookingPaymentMarkClient.Resolve(view));
        Assert.Equal(15000, BookingPaymentMarkClient.SeatDue(view));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-500)]
    public void SeatDue_OfASeatThatOwesNothing_IsZero(long outstanding)
    {
        var view = new PaymentStatusView(PaymentStatus.Completed, 30000, null, outstanding, null, OrderAmountDueKopecks: 30000);

        Assert.Equal(0, BookingPaymentMarkClient.SeatDue(view));
    }
}

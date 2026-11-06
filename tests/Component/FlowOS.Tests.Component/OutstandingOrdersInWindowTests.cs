using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #3478 — what the studio is OWED, for the money view that showed only what it received.
//
// Outstanding-ness is DERIVED from the order's settlements (ADR-0017: paid-state is never stored), so
// these ask the aggregate's own question — the same member the pay key asks. A test that asserted a
// stored flag instead would pass while the two drifted apart, which is the defect this cell exists to end.
public sealed class OutstandingOrdersInWindowTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly PaymentClientId _client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private readonly DateTimeOffset _from = DateTimeOffset.UtcNow.AddDays(-7);
    private readonly DateTimeOffset _to = DateTimeOffset.UtcNow.AddDays(1);

    [Fact]
    public async Task AnOrderWithNoSettlements_IsOwedInFull()
    {
        var order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-1", 25000, "Хатха-йога", DateTimeOffset.UtcNow);

        var result = await Handler(orders: [order], settlements: []).HandleAsync(Query(), CancellationToken.None);

        var debt = Assert.Single(result);
        Assert.Equal(25000, debt.OutstandingKopecks);
        Assert.Equal(0, debt.SettledKopecks);
        Assert.Equal("booking-1", debt.SubjectRef);
    }

    // The whole point of the cell: a settled order is NOT a debt. Without this the list would name every
    // order ever opened, and a money view that cries wolf is one nobody reads.
    // #9386 — «Прибрати»: the host took the debt off its list. The order is exactly as owed as before (the balance is the aggregate's, untouched);
    // only the list stops asking. The control is the same order without the mark, which IS listed.
    // #9386 — a debt whose booking lapsed is still owed (the host can take the money or cancel it) but a reminder would be refused, so the read says so and the list does not offer one.
    [Fact]
    public async Task ALapsedDebt_StaysOnTheList_ButIsNotRemindable()
    {
        var placed = new DateTimeOffset(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);
        var lapsed = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-lapsed", 25000, "Хатха-йога", placed);
        var open = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-open", 25000, "Хатха-йога", placed);
        lapsed.LapseWithoutAttempt(placed);

        var result = await Handler(orders: [lapsed, open], settlements: []).HandleAsync(Query(), CancellationToken.None);

        Assert.False(result.Single(d => d.SubjectRef == "booking-lapsed").Remindable);
        Assert.True(result.Single(d => d.SubjectRef == "booking-open").Remindable);
    }

    [Fact]
    public async Task AHiddenDebt_LeavesTheList_AndTheSameDebtNotHiddenStaysOnIt()
    {
        var placed = new DateTimeOffset(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);
        var hidden = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-hidden", 25000, "Хатха-йога", placed);
        var shown = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-shown", 25000, "Хатха-йога", placed);
        hidden.HideFromHostList(placed);

        var result = await Handler(orders: [hidden, shown], settlements: []).HandleAsync(Query(), CancellationToken.None);

        Assert.Equal("booking-shown", Assert.Single(result).SubjectRef);
        Assert.Equal(25000, hidden.OutstandingKopecks([]));
    }

    [Fact]
    public async Task AFullySettledOrder_IsNotOwed()
    {
        var order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-2", 25000, "Хатха-йога", DateTimeOffset.UtcNow);
        var paid = Settlement(order, 25000, SettlementKind.Cash, accepted: true);

        var result = await Handler(orders: [order], settlements: [paid]).HandleAsync(Query(), CancellationToken.None);

        Assert.Empty(result);
    }

    // A comp settles the order with no money — and it must count, or a waived class would keep appearing
    // as a debt forever and a host would chase money they had already decided not to take (#3416).
    [Fact]
    public async Task ACompedOrder_IsNotOwed()
    {
        var order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-3", 25000, "Хатха-йога", DateTimeOffset.UtcNow);
        var comp = Settlement(order, 25000, SettlementKind.Comp, accepted: true);

        var result = await Handler(orders: [order], settlements: [comp]).HandleAsync(Query(), CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task APartiallySettledOrder_IsOwedOnlyTheRemainder()
    {
        var order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-4", 90000, "Абонемент", DateTimeOffset.UtcNow);
        var part = Settlement(order, 40000, SettlementKind.Cash, accepted: true);

        var result = await Handler(orders: [order], settlements: [part]).HandleAsync(Query(), CancellationToken.None);

        var debt = Assert.Single(result);
        Assert.Equal(50000, debt.OutstandingKopecks);
        Assert.Equal(40000, debt.SettledKopecks);
        Assert.Equal(90000, debt.AmountDueKopecks);
    }

    // A checkout in flight has settled nothing. Counting it would hide a real debt behind an attempt that
    // may never complete — the same presumption #3417 refused when it renamed an expired attempt.
    [Fact]
    public async Task APendingAttempt_SettlesNothing()
    {
        var order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-5", 25000, "Хатха-йога", DateTimeOffset.UtcNow);
        var pending = Settlement(order, 25000, SettlementKind.Charge, accepted: false);

        var result = await Handler(orders: [order], settlements: [pending]).HandleAsync(Query(), CancellationToken.None);

        var debt = Assert.Single(result);
        Assert.Equal(25000, debt.OutstandingKopecks);

        // #3638 — and it is REPORTED as in flight. The balance is genuinely owed, so the row stays here;
        // what changes is what a surface may offer on it, which the surface decides. The feed drops such
        // a row because DebtDetail's «Записати» would be refused (payment.checkout_still_open, DEC-150).
        Assert.True(debt.HasSettlementInFlight);
    }

    // The control: without it, HasSettlementInFlight could be hard-true and the assertion above would
    // still pass, while the feed silently stopped showing every debt it exists to show (#3478).
    [Fact]
    public async Task AnOrderWithNoAttempt_IsNotReportedAsInFlight()
    {
        var order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-6", 25000, "Хатха-йога", DateTimeOffset.UtcNow);

        var result = await Handler(orders: [order], settlements: []).HandleAsync(Query(), CancellationToken.None);

        Assert.False(Assert.Single(result).HasSettlementInFlight);
    }

    // An attempt that ENDED is not in flight. This is what brings the debt row back with no one having to
    // remember to restore it — and it is the case the host actually waits through, since a first checkout
    // expiring is ordinary traffic (PaymentExpiryWorker on a timer).
    [Fact]
    public async Task AnEndedAttempt_IsNotInFlight()
    {
        var order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-7", 25000, "Хатха-йога", DateTimeOffset.UtcNow);
        var expired = Settlement(order, 25000, SettlementKind.Charge, accepted: false);
        expired.Expire(DateTimeOffset.UtcNow);

        var result = await Handler(orders: [order], settlements: [expired]).HandleAsync(Query(), CancellationToken.None);

        var debt = Assert.Single(result);
        Assert.Equal(25000, debt.OutstandingKopecks);
        Assert.False(debt.HasSettlementInFlight);
    }

    // A refund in flight is money going the OTHER way — it is not an attempt to settle this order, and
    // reading it as one would hide a real debt behind a payout.
    [Fact]
    public async Task APendingRefund_IsNotASettlementAttempt()
    {
        var order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "booking-8", 25000, "Хатха-йога", DateTimeOffset.UtcNow);
        var refund = Settlement(order, 25000, SettlementKind.Refund, accepted: false);

        var result = await Handler(orders: [order], settlements: [refund]).HandleAsync(Query(), CancellationToken.None);

        Assert.False(Assert.Single(result).HasSettlementInFlight);
    }

    // #5739 — a wholly unsettled order has no settlement row to read a name off, so the client reads as
    // the generic fallback («Клієнт») unless the order carries its own name from #5739's fix.
    [Fact]
    public async Task AnOrderWithNoSettlements_NamesTheClientFromTheOrderItself()
    {
        var order = Order.Create(
            _tenant, ConnectionOwner.Studio(_tenant), _client, "booking-9", 25000, "Хатха-йога",
            DateTimeOffset.UtcNow, clientDisplayName: "Оксана Ткаченко");

        var result = await Handler(orders: [order], settlements: []).HandleAsync(Query(), CancellationToken.None);

        Assert.Equal("Оксана Ткаченко", Assert.Single(result).ClientDisplayName);
    }

    // A settlement row's own name still wins when one exists — it is the more specific, more recent fact
    // (the order's own name was fixed at booking time and may predate a name change).
    [Fact]
    public async Task ASettlementsOwnDisplayName_TakesPrecedenceOverTheOrders()
    {
        var order = Order.Create(
            _tenant, ConnectionOwner.Studio(_tenant), _client, "booking-10", 25000, "Хатха-йога",
            DateTimeOffset.UtcNow, clientDisplayName: "Оксана Ткаченко");
        var pending = Settlement(order, 25000, SettlementKind.Charge, accepted: false);

        var result = await Handler(orders: [order], settlements: [pending]).HandleAsync(Query(), CancellationToken.None);

        Assert.Equal("Марта", Assert.Single(result).ClientDisplayName);
    }

    private GetOutstandingOrdersInWindowQuery Query() => new(_tenant, _from, _to);

    private GetOutstandingOrdersInWindowQueryHandler Handler(IReadOnlyList<Order> orders, IReadOnlyList<Payment> settlements)
    {
        var orderRepo = Substitute.For<IOrderRepository>();
        orderRepo.GetByTenantInWindowAsync(_tenant, _from, _to, Arg.Any<CancellationToken>()).Returns(orders);

        var paymentRepo = Substitute.For<IPaymentRepository>();
        paymentRepo.GetByOrderAsync(Arg.Any<OrderId>(), _tenant, Arg.Any<CancellationToken>()).Returns(settlements);

        return new GetOutstandingOrdersInWindowQueryHandler(orderRepo, paymentRepo);
    }

    private Payment Settlement(Order order, long kopecks, SettlementKind kind, bool accepted)
    {
        var payment = Payment.Create(
            _tenant, order.Id, _client, $"manual:{Guid.NewGuid():N}", kopecks, order.Description, kind, "Марта");
        if (accepted)
            payment.Accept("cash", DateTimeOffset.UtcNow);
        return payment;
    }
}

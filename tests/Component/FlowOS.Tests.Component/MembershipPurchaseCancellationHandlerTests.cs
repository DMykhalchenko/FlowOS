using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #3738 — an expired payment abandons the purchase AND takes its order off the books. The order half is
// the point: this is the fourth recurrence of "cancelled thing, live Order" (#3674/#3684/#3671), so every
// cancellation test here also asserts what happened to the money, never only the status.
//
// Exercised through MembershipPurchaseOnPaymentExpiredHandler specifically, but every assertion here is
// about the SHARED base (MembershipPurchaseCancellationHandler) — the refusal route moved to a lapse-gated
// handler with its own, different guard after #6426 (see MembershipPurchaseCancellationOnAbandonmentLapseTests)
// and is deliberately not covered here.
//
// Payloads are produced by SERIALIZING THE REAL PaymentExpired event, not by hand-writing the JSON the
// handler expects — a fixture shaped to its own decoder stays green through a rename that breaks the live
// drain.
public sealed class MembershipPurchaseCancellationHandlerTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _clientId = Guid.NewGuid();

    [Fact]
    public async Task RequestedPurchase_IsCancelled_OnExpiry()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);
        var handler = Handler(purchase, order);

        await handler.HandleAsync(Message(purchase), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
        Assert.Equal("membership_purchase.payment_expired", purchase.CancellationReason);
    }

    // The DoD's own wording: the order must be left terminal, "not merely ignored". A cancelled purchase
    // whose order stays live leaves a debt no live checkout can settle and no client owes, and every money
    // view keeps naming it.
    [Fact]
    public async Task CancelledPurchase_LeavesItsOrderVoided_NotLive()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);

        await Handler(purchase, order).HandleAsync(Message(purchase), CancellationToken.None);

        Assert.True(order.IsVoided);
        Assert.Equal(0, order.OutstandingKopecks([]));
    }

    // The control for the assertion above: without the handler the very same order is NOT voided and DOES
    // read as outstanding. Otherwise "voided" could pass on an order that was born that way.
    [Fact]
    public void ControlUntouchedOrderIsLiveAndOutstanding()
    {
        var order = OrderFor(Purchase());

        Assert.False(order.IsVoided);
        Assert.Equal(180000, order.OutstandingKopecks([]));
    }

    // A late or duplicate failure notice after the payment completed is ordinary traffic under
    // at-least-once delivery. MembershipPurchase.Cancel THROWS on a completed purchase, deliberately — so
    // the handler must honour that refusal as a no-op rather than letting it jam the outbox row's retries
    // forever. Both halves are asserted: the status is untouched AND the order is not voided.
    [Fact]
    public async Task CompletedPurchase_IsUntouchedByALateEvent()
    {
        var purchase = Purchase();
        purchase.Complete(new MembershipId(Guid.NewGuid()), DateTimeOffset.UtcNow);
        var order = OrderFor(purchase);

        await Handler(purchase, order).HandleAsync(Message(purchase), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Completed, purchase.Status);
        Assert.Null(purchase.CancellationReason);
        Assert.False(order.IsVoided);
    }

    // Every consumer sees every payment. A booking's subject ref must be read as "not mine" and left
    // entirely alone — mis-parsing it would cancel a membership purchase that has nothing to do with it.
    [Fact]
    public async Task ABookingsPayment_IsNotMine_AndIsIgnored()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);
        var purchases = PurchaseRepository(purchase);

        var message = OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Payments.Domain.Events.PaymentExpired",
            JsonSerializer.Serialize(new PaymentExpired(
                _tenant, PaymentId.New(), BookingPaymentOrderId.For(Guid.NewGuid()), DateTimeOffset.UtcNow, PaymentProvider.LiqPay, SettlementKind.Charge)),
            DateTimeOffset.UtcNow);

        await Handler(purchase, order, purchases).HandleAsync(message, CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Requested, purchase.Status);
        Assert.False(order.IsVoided);
        await purchases.DidNotReceive().FindAsync(Arg.Any<MembershipPurchaseId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    // Money that actually landed is owed BACK, not voided away — Order.Void itself refuses such an order
    // with payment.order_has_settlements, and the handler mirrors that check so the refusal never surfaces
    // as a thrown outbox handler (which would jam retries instead of reporting anything).
    //
    // #6426 note: this is deliberately still the PaymentExpired route, whose GuardsAgainstLiveSiblingOrSettledOrder
    // stays false — the settled-order guard added for the lapse-triggered handler does not apply here (open
    // question flagged in the #6426 design pass, not silently widened).
    [Fact]
    public async Task PurchaseWhoseOrderCarriesASettledPayment_IsCancelledButTheOrderIsLeftStanding()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);
        var settled = Substitute.For<IPaymentRepository>();
        settled.GetByOrderAsync(order.Id, _tenant, Arg.Any<CancellationToken>())
            .Returns([CompletedCharge(order)]);

        await Handler(purchase, order, payments: settled)
            .HandleAsync(Message(purchase), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
        Assert.False(order.IsVoided);
    }

    // #3821 — the settled money must be recorded as OWED BACK, not merely left alone. This branch used to
    // log "left standing for the refund path" and return, naming a path that did not exist: nothing
    // re-examines the order afterwards, so the money sat captured with no obligation anywhere.
    //
    // It is the interleaving #3821's own handler cannot reach — that one keys on the order being VOIDED,
    // and this is exactly the case where the void is REFUSED because money is on it. Reached whenever the
    // late callback commits before PaymentExpired drains, a routine five-second window.
    [Fact]
    public async Task PurchaseWhoseOrderCarriesASettledPayment_RecordsThatMoneyAsRefundOwed()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);
        var charge = CompletedCharge(order);
        var settled = Substitute.For<IPaymentRepository>();
        settled.GetByOrderAsync(order.Id, _tenant, Arg.Any<CancellationToken>()).Returns([charge]);

        await Handler(purchase, order, payments: settled)
            .HandleAsync(Message(purchase), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, charge.Status);
        Assert.Equal(RefundOwedReason.SettledAfterOrderVoided, charge.RefundReason);
        await settled.Received(1).TrySaveConcurrentlyAsync(charge, Arg.Any<CancellationToken>());
    }

    // #11684 — a charge already returned in full has nothing left to owe, so a late settlement is not stamped on it again.
    [Fact]
    public async Task AChargeAlreadyReturnedInFull_IsNotMarkedRefundOwed()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);
        var charge = CompletedCharge(order);
        var returned = Payment.CreateRecordedRefund(_tenant, order.Id, charge, charge.AmountKopecks, $"{charge.ProviderOrderRef}:refund:earlier", "host_recorded", "host-1", new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        var settled = Substitute.For<IPaymentRepository>();
        settled.GetByOrderAsync(order.Id, _tenant, Arg.Any<CancellationToken>()).Returns([charge, returned]);

        await Handler(purchase, order, payments: settled)
            .HandleAsync(Message(purchase), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, charge.Status);
        await settled.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // The control for the assertion above: a row that moved NO money is not owed back. A comp settles the
    // order with nothing changing hands, so flagging it would invent a debt to the client (#3444).
    [Fact]
    public async Task AnOrderSettledByACompOnly_OwesNothingBack()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);
        var comp = Payment.Create(
            _tenant, order.Id, PaymentClientId.ForCrmClient(_clientId),
            MembershipPurchaseOrderId.For(Guid.NewGuid()), 0, "Безліміт на місяць", SettlementKind.Comp);
        comp.Accept("comp", DateTimeOffset.UtcNow);
        var settled = Substitute.For<IPaymentRepository>();
        settled.GetByOrderAsync(order.Id, _tenant, Arg.Any<CancellationToken>()).Returns([comp]);

        await Handler(purchase, order, payments: settled)
            .HandleAsync(Message(purchase), CancellationToken.None);

        Assert.Equal(PaymentStatus.Accepted, comp.Status);
        Assert.False(order.IsVoided);
    }

    // #3736's handler may not have drained yet, or may never have run. Nothing to void, and the purchase
    // must still be cancelled rather than the whole handler failing on the missing order.
    [Fact]
    public async Task PurchaseWithNoOrderYet_IsStillCancelled()
    {
        var purchase = Purchase();
        var orders = Substitute.For<IOrderRepository>();
        orders.FindBySubjectRefAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((Order?)null);

        await Handler(purchase, order: null, orders: orders)
            .HandleAsync(Message(purchase), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
    }

    // #3443 — the subject list is APPEND-ONLY, so an order repointed at another subject is still found by
    // the one it no longer covers. What it stands for NOW is what decides; voiding it here would destroy an
    // obligation that has legitimately moved on.
    [Fact]
    public async Task OrderRepointedAtAnotherSubject_IsNotVoided()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);
        order.RepointSubject(MembershipPurchaseOrderId.For(Guid.NewGuid()), 180000, "Інший абонемент", DateTimeOffset.UtcNow);

        var orders = Substitute.For<IOrderRepository>();
        orders.FindBySubjectRefAsync(_tenant, MembershipPurchaseOrderId.For(purchase.Id.Value), Arg.Any<CancellationToken>())
            .Returns(order);

        await Handler(purchase, order, orders: orders)
            .HandleAsync(Message(purchase), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
        Assert.False(order.IsVoided);
    }

    // #10937 H4 — InitiatePosCharge expires the superseded Tap-to-Phone attempt in the same SaveChanges that
    // creates its replacement, so PaymentExpired always drains with a Pending sibling on the order. Cancelling
    // the purchase then would strand the payer of the new link in RefundOwed. The control is the first test of
    // this class: the same event with no sibling cancels.
    [Fact]
    public async Task PurchaseIsLeftOpen_WhenTheExpiredAttemptWasSupersededByAPendingOne()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);
        var replacement = Payment.Create(
            _tenant, order.Id, PaymentClientId.ForCrmClient(_clientId),
            LiqPayAttemptReference.NewRetryRef(MembershipPurchaseOrderId.For(purchase.Id.Value)),
            180000, purchase.PlanName, provider: PaymentProvider.MonobankTerminal);
        var payments = Substitute.For<IPaymentRepository>();
        payments.GetByOrderAsync(order.Id, _tenant, Arg.Any<CancellationToken>()).Returns([replacement]);

        await Handler(purchase, order, payments: payments).HandleAsync(Message(purchase), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Requested, purchase.Status);
        Assert.False(order.IsVoided);
    }

    private MembershipPurchase Purchase()
    {
        var plan = MembershipPlan.Create(_tenant, "Безліміт на місяць", 0, isUnlimited: true, validityDays: 30, priceKopecks: 180000);
        return MembershipPurchase.Request(plan, new MembershipClientId(_clientId), DateTimeOffset.UtcNow);
    }

    private Order OrderFor(MembershipPurchase purchase) =>
        Order.Create(
            _tenant, ConnectionOwner.Studio(_tenant), PaymentClientId.ForCrmClient(_clientId), MembershipPurchaseOrderId.For(purchase.Id.Value),
            180000, purchase.PlanName, DateTimeOffset.UtcNow);

    private OutboxMessage Message(MembershipPurchase purchase)
    {
        var orderId = MembershipPurchaseOrderId.For(purchase.Id.Value);
        return OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Payments.Domain.Events.PaymentExpired",
            JsonSerializer.Serialize(new PaymentExpired(_tenant, PaymentId.New(), orderId, DateTimeOffset.UtcNow, PaymentProvider.LiqPay, SettlementKind.Charge)),
            DateTimeOffset.UtcNow);
    }

    private MembershipPurchaseCancellationHandler Handler(
        MembershipPurchase purchase,
        Order? order,
        IMembershipPurchaseRepository? purchases = null,
        IOrderRepository? orders = null,
        IPaymentRepository? payments = null)
    {
        purchases ??= PurchaseRepository(purchase);

        if (orders is null)
        {
            orders = Substitute.For<IOrderRepository>();
            orders.FindBySubjectRefAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(order);
        }

        if (payments is null)
        {
            payments = Substitute.For<IPaymentRepository>();
            payments.GetByOrderAsync(Arg.Any<OrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns([]);
        }

        return new MembershipPurchaseOnPaymentExpiredHandler(
            purchases, orders, payments, NullLogger<MembershipPurchaseOnPaymentExpiredHandler>.Instance);
    }

    private IMembershipPurchaseRepository PurchaseRepository(MembershipPurchase purchase)
    {
        var purchases = Substitute.For<IMembershipPurchaseRepository>();
        purchases.FindAsync(purchase.Id, _tenant, Arg.Any<CancellationToken>()).Returns(purchase);
        return purchases;
    }

    private Payment CompletedCharge(Order order)
    {
        var payment = Payment.Create(
            _tenant, order.Id, PaymentClientId.ForCrmClient(_clientId),
            MembershipPurchaseOrderId.For(Guid.NewGuid()), 180000, "Безліміт на місяць");
        payment.MarkCompleted("test", DateTimeOffset.UtcNow);
        return payment;
    }
}

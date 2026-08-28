using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #3988 — the client's tap never reached a payment at all. Measured live 2026-08-12 against a studio with
// no LiqPay connection: two taps, two Requested purchases, two live orders, ZERO payment rows, every
// outbox message handled without error. The four existing cancellation subscribers all key on a Payment
// row's transition, so none of them could ever fire.
//
// Payloads are produced by SERIALIZING THE REAL OrderAbandonedWithoutAttempt event, never by hand-writing
// the JSON the handler expects — a fixture shaped to its own decoder stays green through a rename that
// breaks the live drain, which is the whole failure this bug is an instance of.
public sealed class MembershipPurchaseOnOrderUnattemptedHandlerTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _clientId = Guid.NewGuid();

    [Fact]
    public async Task AnOrderThatNeverReachedAPayment_CancelsItsPurchase()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);

        await Handler(purchase, order).HandleAsync(Message(order), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
        Assert.Equal("membership_purchase.checkout_never_started", purchase.CancellationReason);
    }

    // The order half, which is the half that recurs: a cancelled purchase whose order stays live leaves a
    // debt no checkout can settle and no client owes, and every money view keeps naming it.
    [Fact]
    public async Task AnOrderThatNeverReachedAPayment_IsVoided_NotLeftLive()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);

        await Handler(purchase, order).HandleAsync(Message(order), CancellationToken.None);

        Assert.True(order.IsVoided);
        Assert.Equal(0, order.OutstandingKopecks([]));
    }

    // The control for both assertions above: the same order, untouched, is live and outstanding. Without
    // it "voided" could be passing on an order that was born that way.
    [Fact]
    public void ControlUntouchedOrderIsLiveAndOutstanding()
    {
        var order = OrderFor(Purchase());

        Assert.False(order.IsVoided);
        Assert.Equal(180000, order.OutstandingKopecks([]));
    }

    // A BOOKING's unattempted order must be left entirely alone, and this is the reason the sweep
    // announces instead of voiding. Book-then-pay means the seat is real and the studio can still settle it
    // at the desk; pay-then-get means a membership without money is nothing. Voiding on the Payments side
    // would have destroyed the first to fix the second.
    [Fact]
    public async Task ABookingsUnattemptedOrder_IsNotMine_AndIsIgnored()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);
        var purchases = PurchaseRepository(purchase);

        var message = OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Payments.Domain.Events.OrderAbandonedWithoutAttempt",
            JsonSerializer.Serialize(new OrderAbandonedWithoutAttempt(
                _tenant, order.Id, BookingPaymentOrderId.For(Guid.NewGuid()), DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

        await Handler(purchase, order, purchases).HandleAsync(message, CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Requested, purchase.Status);
        Assert.False(order.IsVoided);
        await purchases.DidNotReceive().FindAsync(Arg.Any<MembershipPurchaseId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    // The event carries BOTH an OrderId (the Payments-side aggregate id) and a SubjectRef, and only the
    // second identifies a membership purchase. Reading the wrong one parses false on every event and the
    // handler silently does nothing — a failure indistinguishable from working correctly, which is why it
    // is asserted rather than left to the reading of the code.
    [Fact]
    public async Task TheSubjectRefIsWhatIdentifiesThePurchase_NotTheOrdersOwnId()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);

        // An order id that is a valid Guid but is NOT the purchase's: if the handler parsed OrderId instead
        // of SubjectRef, it would either miss this purchase or act on the wrong one.
        Assert.NotEqual(order.Id.Value, purchase.Id.Value);

        await Handler(purchase, order).HandleAsync(Message(order), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
    }

    // A purchase that completed between the sweep's read and this drain is left exactly as it stands. The
    // aggregate THROWS on a completed purchase deliberately, and an outbox handler must honour that as a
    // no-op rather than jamming the row's retries forever.
    [Fact]
    public async Task CompletedPurchase_IsUntouched()
    {
        var purchase = Purchase();
        purchase.Complete(new MembershipId(Guid.NewGuid()), DateTimeOffset.UtcNow);
        var order = OrderFor(purchase);

        await Handler(purchase, order).HandleAsync(Message(order), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Completed, purchase.Status);
        Assert.Null(purchase.CancellationReason);
        Assert.False(order.IsVoided);
    }

    // At-least-once delivery: a replay must not raise a second cancellation or overwrite the first reason.
    [Fact]
    public async Task ARedeliveryChangesNothing()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);
        var handler = Handler(purchase, order);

        await handler.HandleAsync(Message(order), CancellationToken.None);
        var cancelledAt = purchase.CancelledAt;

        await handler.HandleAsync(Message(order), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
        Assert.Equal(cancelledAt, purchase.CancelledAt);
        Assert.Equal("membership_purchase.checkout_never_started", purchase.CancellationReason);
    }

    // The premise of this trigger is an ABSENCE, measured by the sweep's SELECT and not revalidated when the
    // outbox row drains — and an absence can stop being true in between. The sequence is ordinary: the order
    // sits 24h+ after a refused checkout, the client returns and taps Pay, the checkout creates a PENDING
    // payment, and the announcement drains a moment later (the first tick after a deploy is exactly when the
    // outbox has a backlog).
    //
    // Without the re-check the purchase is cancelled and its order voided WHILE THE CLIENT IS ON THE
    // PROVIDER'S PAGE; when the money lands, MembershipGrantOnSettlementHandler takes its cancelled branch
    // and logs that this client has paid for nothing with no refund recorded. A Pending row is not enough to
    // stop the base's void guard, which refuses only on Completed/Accepted — so this must be its own check.
    [Fact]
    public async Task AnOrderThatGotAPendingPaymentAfterTheSweepRead_IsLeftAlone()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);

        var pending = Payment.Create(
            _tenant, order.Id, PaymentClientId.ForCrmClient(_clientId), order.CurrentSubjectRef,
            180000, purchase.PlanName, SettlementKind.Charge);

        Assert.Equal(PaymentStatus.Pending, pending.Status);

        var payments = Substitute.For<IPaymentRepository>();
        payments.GetByOrderAsync(Arg.Any<OrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns([pending]);

        await Handler(purchase, order, payments: payments).HandleAsync(Message(order), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Requested, purchase.Status);
        Assert.Null(purchase.CancellationReason);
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

    private OutboxMessage Message(Order order) =>
        OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Payments.Domain.Events.OrderAbandonedWithoutAttempt",
            JsonSerializer.Serialize(new OrderAbandonedWithoutAttempt(
                _tenant, order.Id, order.CurrentSubjectRef, DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    private MembershipPurchaseOnOrderUnattemptedHandler Handler(
        MembershipPurchase purchase,
        Order order,
        IMembershipPurchaseRepository? purchases = null,
        IPaymentRepository? payments = null)
    {
        purchases ??= PurchaseRepository(purchase);

        var orders = Substitute.For<IOrderRepository>();
        orders.FindBySubjectRefAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(order);

        if (payments is null)
        {
            payments = Substitute.For<IPaymentRepository>();
            payments.GetByOrderAsync(Arg.Any<OrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns([]);
        }

        return new MembershipPurchaseOnOrderUnattemptedHandler(
            purchases, orders, payments, NullLogger<MembershipPurchaseOnOrderUnattemptedHandler>.Instance);
    }

    private IMembershipPurchaseRepository PurchaseRepository(MembershipPurchase purchase)
    {
        var purchases = Substitute.For<IMembershipPurchaseRepository>();
        purchases.FindAsync(purchase.Id, _tenant, Arg.Any<CancellationToken>()).Returns(purchase);
        return purchases;
    }
}

using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #3821 — money landing AFTER its order was voided is owed back. The mirror of #3699, which sweeps at void
// time and therefore cannot see a settlement that arrives one second later.
//
// Every test here asserts against a CONTROL, because "the payment is RefundOwed" is satisfiable by a row
// that was born that way, and "nothing happened" is satisfiable by a handler that never ran at all.
public sealed class PaymentRefundOwedOnSettlementOfVoidedOrderHandlerTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _clientId = Guid.NewGuid();

    // The sequence from the issue, in order: the payment ages out, the order is voided because of that, and
    // THEN the provider's late callback completes the payment. Payment.IsSettleable admits Expired, so this
    // is a real transition and not a contrived one.
    [Fact]
    public async Task ALateCallbackSettlingAnExpiredPayment_LeavesItRefundOwed()
    {
        var (order, payment) = OrderWithPayment();
        payment.Expire(DateTimeOffset.UtcNow);
        order.Void([], "membership_purchase.payment_expired", DateTimeOffset.UtcNow);
        payment.MarkCompleted("late-callback", DateTimeOffset.UtcNow);

        await Handler(order, payment).HandleAsync(Message(payment), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
        Assert.Equal(RefundOwedReason.SettledAfterOrderVoided, payment.RefundReason);
    }

    // THE control. The same handler, the same event, the same payment — only the order is still standing.
    // Without this, the assertion above passes for a handler that marks every settlement refund-owed.
    [Fact]
    public async Task TheSameSettlementAgainstALIVEOrder_IsLeftCompleted()
    {
        var (order, payment) = OrderWithPayment();
        payment.MarkCompleted("callback", DateTimeOffset.UtcNow);

        await Handler(order, payment).HandleAsync(Message(payment), CancellationToken.None);

        Assert.False(order.IsVoided);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Null(payment.RefundReason);
    }

    // The wiring, which is the one part that can silently do NOTHING. Every test below calls HandleAsync
    // directly, so a typo in an EventType string — or a subclass registered for an event that no longer
    // exists — would leave the whole suite green while OutboxDrainer finds no subscriber and stamps the row
    // handled-with-no-subscriber, by design and without complaint. Keyed off `typeof(...).FullName` rather
    // than a literal, because two matching literals prove only that they match each other.
    [Fact]
    public void EachSubclass_DeclaresTheRealEventTypeItIsRegisteredFor()
    {
        var (order, payment) = OrderWithPayment();
        var payments = PaymentRepository(payment);
        var orders = OrderRepository(order);

        Assert.Equal(
            typeof(PaymentCompleted).FullName,
            new PaymentCompletedOnVoidedOrderHandler(payments, orders, NullLogger<PaymentCompletedOnVoidedOrderHandler>.Instance).EventType);
        Assert.Equal(
            typeof(PaymentAccepted).FullName,
            new PaymentAcceptedOnVoidedOrderHandler(payments, orders, NullLogger<PaymentAcceptedOnVoidedOrderHandler>.Instance).EventType);
        Assert.Equal(
            typeof(MonobankPaymentCompleted).FullName,
            new MonobankPaymentCompletedOnVoidedOrderHandler(payments, orders, NullLogger<MonobankPaymentCompletedOnVoidedOrderHandler>.Instance).EventType);
        Assert.Equal(
            typeof(PosChargeCompleted).FullName,
            new PosChargeCompletedOnVoidedOrderHandler(payments, orders, NullLogger<PosChargeCompletedOnVoidedOrderHandler>.Instance).EventType);
    }

    // Cash recorded against a voided order strands a client exactly as thoroughly as a late card callback,
    // which is why the handler is registered for every settlement event rather than for PaymentCompleted
    // alone. Driven through the real subclasses so the registration shape is covered, not just the base.
    [Theory]
    [InlineData("FlowOS.Modules.Payments.Domain.Events.PaymentAccepted")]
    [InlineData("FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted")]
    [InlineData("FlowOS.Modules.Payments.Domain.Events.PosChargeCompleted")]
    public async Task EverySettlementEvent_IsCovered_NotOnlyTheCardCallback(string eventType)
    {
        var (order, payment) = OrderWithPayment(SettlementKind.Cash);
        order.Void([], "order_cancelled", DateTimeOffset.UtcNow);
        payment.Accept("cash", DateTimeOffset.UtcNow);

        var message = OutboxMessage.For(
            _tenant, eventType,
            JsonSerializer.Serialize(new PaymentAccepted(_tenant, payment.Id, payment.ProviderOrderRef, "cash", DateTimeOffset.UtcNow, Provider: null)),
            DateTimeOffset.UtcNow);

        await HandlerFor(eventType, order, payment).HandleAsync(message, CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
    }

    // #10908 — a Monobank success inside the failure grace completes the payment through the ordinary path and raises the ordinary MonobankPaymentCompleted, so this handler still turns it into
    // RefundOwed when the order was voided in between.
    [Fact]
    public async Task AMonobankSuccessInsideTheFailureGrace_OnAVoidedOrder_EndsRefundOwed()
    {
        var at = new DateTimeOffset(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);
        var (order, payment) = OrderWithPayment();
        payment.AttachMonobankInvoice(new MonobankInvoiceId("inv_grace_voided"), "https://pay.monobank.ua/x", at);
        payment.MarkFailedByMonobank("63", "{}", at);
        order.Void([], "booking.cancelled", at);

        Assert.True(payment.MarkCompletedByMonobankAfterFailure("{}", at.AddMinutes(4)));
        Assert.Equal(PaymentStatus.Completed, payment.Status);

        var eventType = typeof(MonobankPaymentCompleted).FullName!;
        var message = OutboxMessage.For(
            _tenant, eventType,
            JsonSerializer.Serialize(new MonobankPaymentCompleted(_tenant, payment.Id, payment.ProviderOrderRef, new MonobankInvoiceId("inv_grace_voided"), at.AddMinutes(4))),
            at.AddMinutes(4));

        await HandlerFor(eventType, order, payment).HandleAsync(message, CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
        Assert.Equal(RefundOwedReason.SettledAfterOrderVoided, payment.RefundReason);
    }

    // A Comp or WriteOff settles the order with NOTHING changing hands, so "refunding" it would invent an
    // obligation to send someone money they never paid. Same rule as the #3699 twin.
    [Theory]
    [InlineData(SettlementKind.Comp)]
    [InlineData(SettlementKind.WriteOff)]
    public async Task AKindThatMovedNoMoney_IsNotOwedBack(SettlementKind kind)
    {
        var (order, payment) = OrderWithPayment(kind, amountKopecks: 0);
        order.Void([], "order_cancelled", DateTimeOffset.UtcNow);
        payment.Accept("comp", DateTimeOffset.UtcNow);

        await Handler(order, payment).HandleAsync(Message(payment), CancellationToken.None);

        Assert.Equal(PaymentStatus.Accepted, payment.Status);
    }

    // At-least-once delivery: the same event arrives twice. MarkRefundOwed returns early on a row that is
    // already RefundOwed, but the handler must reach that guard at all — and must not throw on the way,
    // since a throwing outbox handler jams its row's retries forever.
    [Fact]
    public async Task ARedeliveredEvent_IsANoOp_AndDoesNotThrow()
    {
        var (order, payment) = OrderWithPayment();
        order.Void([], "order_cancelled", DateTimeOffset.UtcNow);
        payment.MarkCompleted("callback", DateTimeOffset.UtcNow);
        var handler = Handler(order, payment);
        var message = Message(payment);

        await handler.HandleAsync(message, CancellationToken.None);
        var owedAt = payment.RefundOwedAt;
        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
        Assert.Equal(owedAt, payment.RefundOwedAt);
    }

    // #3699's handler already ran at void time and swept the settlements that existed then. A row it
    // already marked must not be disturbed — and must not throw here, which is what would happen if the
    // handler called MarkRefundOwed without reading the current status first.
    //
    // #3824 folded the void-time sweep's reason into the same RefundOwedReason.SettledAfterOrderVoided
    // this handler also writes, so RefundReason alone can no longer distinguish "left alone" from
    // "overwritten with the same value" — asserting RefundOwedAt is unchanged is what actually proves
    // the guard skipped a second write, the same control ARedeliveredEvent_IsANoOp_AndDoesNotThrow above uses.
    [Fact]
    public async Task ARowAlreadyMarkedByTheVoidTimeSweep_IsLeftAlone()
    {
        var (order, payment) = OrderWithPayment();
        payment.MarkCompleted("callback", DateTimeOffset.UtcNow);
        order.Void([], "order_cancelled", DateTimeOffset.UtcNow);
        payment.MarkRefundOwed(RefundOwedReason.SettledAfterOrderVoided, DateTimeOffset.UtcNow);
        var owedAt = payment.RefundOwedAt;

        await Handler(order, payment).HandleAsync(Message(payment), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
        Assert.Equal(RefundOwedReason.SettledAfterOrderVoided, payment.RefundReason);
        Assert.Equal(owedAt, payment.RefundOwedAt);
    }

    // A payment this tenant does not have — a stale event, or one for another tenant. Nothing to do, and
    // nothing to fail over; asserted through the order repository never being consulted.
    [Fact]
    public async Task AnUnknownPayment_IsIgnored()
    {
        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(Arg.Any<PaymentId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns((Payment?)null);
        var orders = Substitute.For<IOrderRepository>();
        var (_, payment) = OrderWithPayment();

        await new PaymentCompletedOnVoidedOrderHandler(
                payments, orders, NullLogger<PaymentCompletedOnVoidedOrderHandler>.Instance)
            .HandleAsync(Message(payment), CancellationToken.None);

        await orders.DidNotReceive().FindAsync(Arg.Any<OrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    private (Order Order, Payment Payment) OrderWithPayment(
        SettlementKind kind = SettlementKind.Charge, long amountKopecks = 180000)
    {
        var subjectRef = MembershipPurchaseOrderId.For(Guid.NewGuid());
        var order = Order.Create(
            _tenant, ConnectionOwner.Studio(_tenant), PaymentClientId.ForCrmClient(_clientId), subjectRef, 180000, "Безліміт на місяць", DateTimeOffset.UtcNow);
        var payment = Payment.Create(
            _tenant, order.Id, PaymentClientId.ForCrmClient(_clientId), subjectRef, amountKopecks,
            "Безліміт на місяць", kind);
        return (order, payment);
    }

    private OutboxMessage Message(Payment payment) =>
        OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Payments.Domain.Events.PaymentCompleted",
            JsonSerializer.Serialize(new PaymentCompleted(
                _tenant, payment.Id, payment.ProviderOrderRef, DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    private PaymentRefundOwedOnSettlementOfVoidedOrderHandler Handler(Order order, Payment payment) =>
        new PaymentCompletedOnVoidedOrderHandler(
            PaymentRepository(payment), OrderRepository(order), NullLogger<PaymentCompletedOnVoidedOrderHandler>.Instance);

    private PaymentRefundOwedOnSettlementOfVoidedOrderHandler HandlerFor(string eventType, Order order, Payment payment)
    {
        var payments = PaymentRepository(payment);
        var orders = OrderRepository(order);

        return eventType switch
        {
            "FlowOS.Modules.Payments.Domain.Events.PaymentAccepted" =>
                new PaymentAcceptedOnVoidedOrderHandler(payments, orders, NullLogger<PaymentAcceptedOnVoidedOrderHandler>.Instance),
            "FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted" =>
                new MonobankPaymentCompletedOnVoidedOrderHandler(payments, orders, NullLogger<MonobankPaymentCompletedOnVoidedOrderHandler>.Instance),
            "FlowOS.Modules.Payments.Domain.Events.PosChargeCompleted" =>
                new PosChargeCompletedOnVoidedOrderHandler(payments, orders, NullLogger<PosChargeCompletedOnVoidedOrderHandler>.Instance),
            _ => throw new ArgumentOutOfRangeException(nameof(eventType), eventType, "No handler for this event type."),
        };
    }

    private IPaymentRepository PaymentRepository(Payment payment)
    {
        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(payment.Id, _tenant, Arg.Any<CancellationToken>()).Returns(payment);
        return payments;
    }

    private IOrderRepository OrderRepository(Order order)
    {
        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(order.Id, _tenant, Arg.Any<CancellationToken>()).Returns(order);
        return orders;
    }
}

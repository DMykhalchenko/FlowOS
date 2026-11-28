using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ShopOrderCancelled = FlowOS.Modules.Shop.Domain.Events.OrderCancelled;
using ShopOrderId = FlowOS.Modules.Shop.Domain.ValueObjects.OrderId;

namespace FlowOS.Tests.Component;

// #6088 / #5950 — the shop-order twin of PaymentRefundOwedOnBookingCancellationHandlerTests. Shop orders
// carry no repoint concept, so the reschedule-shaped tests in the booking suite have no equivalent here;
// everything else mirrors it.
public sealed class PaymentRefundOwedOnShopOrderCancellationHandlerTests
{
    private readonly TenantId _tenant = TenantId.New();
    private static readonly Guid CancelledOrderId = Guid.NewGuid();
    private static readonly string SubjectRef = ShopOrderPaymentOrderId.For(CancelledOrderId);

    private readonly PaymentClientId _client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private readonly Order _order;

    public PaymentRefundOwedOnShopOrderCancellationHandlerTests()
        => _order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, SubjectRef, 45000, "Килимок для йоги ×1", DateTimeOffset.UtcNow);

    [Fact]
    public async Task CompletedPayment_TransitionsToRefundOwed()
    {
        var payment = CompletedPayment();
        var (payments, orders) = RepositoriesReturning(payment);

        await new PaymentRefundOwedOnShopOrderCancellationHandler(payments, orders, NullLogger<PaymentRefundOwedOnShopOrderCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
        Assert.Equal(RefundOwedReason.ShopOrderCancelled, payment.RefundReason);
        await payments.Received(1).TrySaveConcurrentlyAsync(payment, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AcceptedPayment_TransitionsToRefundOwed()
    {
        var payment = NewPayment();
        payment.Accept("cash", DateTimeOffset.UtcNow);
        var (payments, orders) = RepositoriesReturning(payment);

        await new PaymentRefundOwedOnShopOrderCancellationHandler(payments, orders, NullLogger<PaymentRefundOwedOnShopOrderCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
    }

    // No order was ever provisioned for this shop order — either the placement handler never ran (the
    // order was poisoned) or, for an event this old, never existed. Either way, nothing to owe back.
    [Fact]
    public async Task NoLinkedOrder_DoesNothing()
    {
        var payments = Substitute.For<IPaymentRepository>();
        var orders = Substitute.For<IOrderRepository>();
        orders.FindBySubjectRefAsync(_tenant, SubjectRef, Arg.Any<CancellationToken>()).Returns((Order?)null);

        await new PaymentRefundOwedOnShopOrderCancellationHandler(payments, orders, NullLogger<PaymentRefundOwedOnShopOrderCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        await payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // An order with no settlement row against it — cancelled before anything was collected. #3684's rule,
    // extended to shop orders: the obligation is gone entirely, so void it.
    [Fact]
    public async Task OrderWithNoSettlement_VoidsTheOrder()
    {
        var (payments, orders) = RepositoriesReturning();

        await new PaymentRefundOwedOnShopOrderCancellationHandler(payments, orders, NullLogger<PaymentRefundOwedOnShopOrderCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.True(_order.IsVoided);
        Assert.Equal("shop.order_cancelled", _order.VoidReason);
        await orders.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PendingPayment_VoidsTheOrder()
    {
        var payment = NewPayment();
        var (payments, orders) = RepositoriesReturning(payment);

        await new PaymentRefundOwedOnShopOrderCancellationHandler(payments, orders, NullLogger<PaymentRefundOwedOnShopOrderCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.Pending, payment.Status);
        Assert.True(_order.IsVoided);
        await orders.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // A Comp/WriteOff row settled the order with no money changing hands — flagging it RefundOwed would
    // tell the host to hand back money nobody ever collected.
    [Fact]
    public async Task CompRow_IsNotFlaggedRefundOwed()
    {
        var charge = CompletedPayment();
        var comp = CompPayment("shop-order-comp-second");
        var (payments, orders) = RepositoriesReturning(charge, comp);

        await new PaymentRefundOwedOnShopOrderCancellationHandler(payments, orders, NullLogger<PaymentRefundOwedOnShopOrderCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, charge.Status);
        Assert.Equal(PaymentStatus.Accepted, comp.Status);
    }

    // Delivery is at-least-once: a replay of the same cancellation must not throw on an already
    // RefundOwed payment or an already-voided order.
    [Fact]
    public async Task ReplayingTheSameCancellation_DoesNotThrow()
    {
        var payment = CompletedPayment();
        payment.MarkRefundOwed(RefundOwedReason.ShopOrderCancelled, DateTimeOffset.UtcNow);
        var (payments, orders) = RepositoriesReturning(payment);

        await new PaymentRefundOwedOnShopOrderCancellationHandler(payments, orders, NullLogger<PaymentRefundOwedOnShopOrderCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
    }

    [Fact]
    public async Task ReplayingAVoid_DoesNotThrow()
    {
        var payment = NewPayment();
        var (payments, orders) = RepositoriesReturning(payment);
        _order.Void([], "shop.order_cancelled", DateTimeOffset.UtcNow);

        await new PaymentRefundOwedOnShopOrderCancellationHandler(payments, orders, NullLogger<PaymentRefundOwedOnShopOrderCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.True(_order.IsVoided);
    }

    private Payment NewPayment(string? providerOrderRef = null)
        => Payment.Create(_tenant, _order.Id, _client, providerOrderRef ?? SubjectRef, 45000, "Килимок для йоги ×1");

    private Payment CompPayment(string? providerOrderRef = null)
    {
        var payment = Payment.Create(_tenant, _order.Id, _client, providerOrderRef ?? SubjectRef, 45000, "Килимок для йоги ×1",
            SettlementKind.Comp);
        payment.Accept("comp", DateTimeOffset.UtcNow);
        return payment;
    }

    // #11684 — a charge already returned in full has nothing left to owe.
    [Fact]
    public async Task AChargeAlreadyReturnedInFull_IsNotMarkedRefundOwed()
    {
        var payment = CompletedPayment();
        var returned = Payment.CreateRecordedRefund(_tenant, _order.Id, payment, payment.AmountKopecks, $"{SubjectRef}:refund:earlier", "host_recorded", "host-1", new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        var (payments, orders) = RepositoriesReturning(payment, returned);

        await new PaymentRefundOwedOnShopOrderCancellationHandler(payments, orders, NullLogger<PaymentRefundOwedOnShopOrderCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, payment.Status);
        await payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    private Payment CompletedPayment()
    {
        var payment = NewPayment();
        payment.MarkCompleted("callback", DateTimeOffset.UtcNow);
        return payment;
    }

    private (IPaymentRepository Payments, IOrderRepository Orders) RepositoriesReturning(params Payment[] settlements)
    {
        var payments = Substitute.For<IPaymentRepository>();
        var orders = Substitute.For<IOrderRepository>();
        orders.FindBySubjectRefAsync(_tenant, SubjectRef, Arg.Any<CancellationToken>()).Returns(_order);
        payments.GetByOrderAsync(_order.Id, _tenant, Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<Payment>>(settlements.ToList());
        return (payments, orders);
    }

    private OutboxMessage CancellationMessage() =>
        OutboxMessage.For(
            _tenant,
            typeof(ShopOrderCancelled).FullName!,
            JsonSerializer.Serialize(new ShopOrderCancelled(_tenant, new ShopOrderId(CancelledOrderId), DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);
}

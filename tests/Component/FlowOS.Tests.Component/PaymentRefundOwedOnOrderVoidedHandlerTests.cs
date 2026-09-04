using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #3699 — the race-independent twin of PaymentRefundOwedOnBookingCancellationHandlerTests. That handler
// and ProcessLiqPayCallbackHandler each read the Order once and can both miss a concurrent Void; this
// handler fires AFTER the void's own commit and re-reads settlements fresh, so it must transition a
// payment to RefundOwed regardless of which writer produced the Completed row.
public sealed class PaymentRefundOwedOnOrderVoidedHandlerTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly PaymentClientId _client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private readonly Order _order;

    public PaymentRefundOwedOnOrderVoidedHandlerTests()
        => _order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, "order-3699", 10000, "Class", DateTimeOffset.UtcNow);

    [Fact]
    public async Task CompletedPayment_TransitionsToRefundOwed()
    {
        var payment = CompletedPayment();
        var payments = RepositoryReturning(payment);

        await new PaymentRefundOwedOnOrderVoidedHandler(payments, NullLogger<PaymentRefundOwedOnOrderVoidedHandler>.Instance)
            .HandleAsync(VoidedMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
        await payments.Received(1).TrySaveConcurrentlyAsync(payment, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AcceptedPayment_TransitionsToRefundOwed()
    {
        var payment = NewPayment();
        payment.Accept("cash", DateTimeOffset.UtcNow);
        var payments = RepositoryReturning(payment);

        await new PaymentRefundOwedOnOrderVoidedHandler(payments, NullLogger<PaymentRefundOwedOnOrderVoidedHandler>.Instance)
            .HandleAsync(VoidedMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
    }

    // The comp/write-off exclusion mirrors the cancellation handler's: no money changed hands, so nothing
    // is owed back.
    [Fact]
    public async Task CompRow_IsNotFlaggedRefundOwed()
    {
        var comp = Payment.Create(_tenant, _order.Id, _client, "order-3699-comp", 10000, "Class", SettlementKind.Comp);
        comp.Accept("comp", DateTimeOffset.UtcNow);
        var payments = RepositoryReturning(comp);

        await new PaymentRefundOwedOnOrderVoidedHandler(payments, NullLogger<PaymentRefundOwedOnOrderVoidedHandler>.Instance)
            .HandleAsync(VoidedMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.Accepted, comp.Status);
        await payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // No settled row on the order (the ordinary #3684 void case, nothing ever collected) — nothing to do.
    [Fact]
    public async Task NoSettledRow_DoesNothing()
    {
        var payments = RepositoryReturning();

        await new PaymentRefundOwedOnOrderVoidedHandler(payments, NullLogger<PaymentRefundOwedOnOrderVoidedHandler>.Instance)
            .HandleAsync(VoidedMessage(), CancellationToken.None);

        await payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // Delivery is at-least-once: a replay must not throw on an already RefundOwed payment.
    [Fact]
    public async Task ReplayingTheSameVoid_DoesNotThrow()
    {
        var payment = CompletedPayment();
        payment.MarkRefundOwed(RefundOwedReason.SettledAfterOrderVoided, DateTimeOffset.UtcNow);
        var payments = RepositoryReturning(payment);

        await new PaymentRefundOwedOnOrderVoidedHandler(payments, NullLogger<PaymentRefundOwedOnOrderVoidedHandler>.Instance)
            .HandleAsync(VoidedMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
    }

    private Payment NewPayment() => Payment.Create(_tenant, _order.Id, _client, "order-3699", 10000, "Class");

    private Payment CompletedPayment()
    {
        var payment = NewPayment();
        payment.MarkCompleted("callback", DateTimeOffset.UtcNow);
        return payment;
    }

    private IPaymentRepository RepositoryReturning(params Payment[] settlements)
    {
        var payments = Substitute.For<IPaymentRepository>();
        payments.GetByOrderAsync(_order.Id, _tenant, Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<Payment>>(settlements.ToList());
        return payments;
    }

    private OutboxMessage VoidedMessage() =>
        OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Payments.Domain.Events.OrderVoided",
            JsonSerializer.Serialize(new
            {
                TenantId = new { Value = _tenant.Value },
                OrderId = new { Value = _order.Id.Value },
                Reason = "booking.cancelled",
                OccurredAt = DateTimeOffset.UtcNow,
            }),
            DateTimeOffset.UtcNow);
}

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
    private static readonly DateTimeOffset Settled = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);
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

    // #10905 (audit M9) — a lost race used to be logged and dropped, and the outbox treats a handler that returns as delivered, so a payment the winner
    // left Completed was never recorded as owed. It is reloaded and marked again once.
    [Fact]
    public async Task ALostRace_WhereTheWinnerLeftThePaymentSettled_IsReloadedAndMarkedRefundOwed()
    {
        var payment = CompletedPayment();
        var payments = RepositoryReturning(payment);
        var reloaded = CompletedPayment();
        payments.TrySaveConcurrentlyAsync(payment, Arg.Any<CancellationToken>()).Returns(false);
        payments.FindAsync(payment.Id, _tenant, Arg.Any<CancellationToken>()).Returns(reloaded);
        payments.TrySaveConcurrentlyAsync(reloaded, Arg.Any<CancellationToken>()).Returns(true);

        await new PaymentRefundOwedOnOrderVoidedHandler(payments, NullLogger<PaymentRefundOwedOnOrderVoidedHandler>.Instance)
            .HandleAsync(VoidedMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, reloaded.Status);
        await payments.Received(1).TrySaveConcurrentlyAsync(reloaded, Arg.Any<CancellationToken>());
    }

    // The winner already recorded the obligation (or paid it): nothing to add, and no second write.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALostRace_WhereTheWinnerAlreadyRecordedOrPaid_WritesNothingMore(bool refunded)
    {
        var payment = CompletedPayment();
        var payments = RepositoryReturning(payment);
        var reloaded = CompletedPayment();
        if (refunded)
            reloaded.MarkRefunded("booking.cancelled", Settled);
        else
            reloaded.MarkRefundOwed(RefundOwedReason.SettledAfterOrderVoided, Settled);
        payments.TrySaveConcurrentlyAsync(payment, Arg.Any<CancellationToken>()).Returns(false);
        payments.FindAsync(payment.Id, _tenant, Arg.Any<CancellationToken>()).Returns(reloaded);

        await new PaymentRefundOwedOnOrderVoidedHandler(payments, NullLogger<PaymentRefundOwedOnOrderVoidedHandler>.Instance)
            .HandleAsync(VoidedMessage(), CancellationToken.None);

        await payments.DidNotReceive().TrySaveConcurrentlyAsync(reloaded, Arg.Any<CancellationToken>());
        Assert.Equal(refunded ? PaymentStatus.Refunded : PaymentStatus.RefundOwed, reloaded.Status);
    }

    // A second lost race throws, so the outbox redelivers the message instead of dropping the obligation.
    [Fact]
    public async Task ASecondLostRace_Throws_SoTheOutboxRedelivers()
    {
        var payment = CompletedPayment();
        var payments = RepositoryReturning(payment);
        var reloaded = CompletedPayment();
        payments.TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(false);
        payments.FindAsync(payment.Id, _tenant, Arg.Any<CancellationToken>()).Returns(reloaded);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new PaymentRefundOwedOnOrderVoidedHandler(payments, NullLogger<PaymentRefundOwedOnOrderVoidedHandler>.Instance)
                .HandleAsync(VoidedMessage(), CancellationToken.None));

        Assert.Equal("payment.concurrent_modification", error.Message);
    }

    // #11684 — a charge already returned in full has nothing left to owe, whichever path voided the order.
    [Fact]
    public async Task AChargeAlreadyReturnedInFull_IsNotMarkedRefundOwed()
    {
        var payment = CompletedPayment();
        var returned = Payment.CreateRecordedRefund(_tenant, _order.Id, payment, 10000, "order-3699:refund:earlier", "host_recorded", "host-1", new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        var payments = RepositoryReturning(payment, returned);

        await new PaymentRefundOwedOnOrderVoidedHandler(payments, NullLogger<PaymentRefundOwedOnOrderVoidedHandler>.Instance)
            .HandleAsync(VoidedMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, payment.Status);
        await payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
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

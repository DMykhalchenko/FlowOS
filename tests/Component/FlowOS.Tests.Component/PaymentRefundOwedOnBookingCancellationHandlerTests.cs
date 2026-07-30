using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using NSubstitute;

namespace FlowOS.Tests.Component;

// DEC-069 (#3415) — cancelling a paid booking used to leave the money kept with nothing recording it
// was owed back. The assertion that matters is the same shape as the waitlist handler's: not "the
// handler ran", but that a REAL Payment aggregate transitioned through its own guard.
public sealed class PaymentRefundOwedOnBookingCancellationHandlerTests
{
    private readonly TenantId _tenant = TenantId.New();
    private static readonly Guid CancelledBookingId = Guid.NewGuid();
    private static readonly string OrderId = BookingPaymentOrderId.For(CancelledBookingId);

    [Fact]
    public async Task CompletedPayment_TransitionsToRefundOwed()
    {
        var payment = CompletedPayment();
        var repository = RepositoryReturning(payment);

        await new PaymentRefundOwedOnBookingCancellationHandler(repository)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
        await repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AcceptedPayment_TransitionsToRefundOwed()
    {
        var payment = Payment.Create(_tenant, new PaymentClientId(Guid.NewGuid()), OrderId, 10000, "Class");
        payment.Accept("cash", DateTimeOffset.UtcNow);
        var repository = RepositoryReturning(payment);

        await new PaymentRefundOwedOnBookingCancellationHandler(repository)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
    }

    // No payment ever existed for this booking (unpaid, or a trial) — nothing to owe back, and no save.
    [Fact]
    public async Task NoLinkedPayment_DoesNothing()
    {
        var repository = Substitute.For<IPaymentRepository>();
        repository.FindByOrderIdAsync(_tenant, OrderId, Arg.Any<CancellationToken>())
            .Returns((Payment?)null);

        await new PaymentRefundOwedOnBookingCancellationHandler(repository)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        await repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // A Pending payment (never completed) has no money to owe back.
    [Fact]
    public async Task PendingPayment_DoesNothing()
    {
        var payment = Payment.Create(_tenant, new PaymentClientId(Guid.NewGuid()), OrderId, 10000, "Class");
        var repository = RepositoryReturning(payment);

        await new PaymentRefundOwedOnBookingCancellationHandler(repository)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.Pending, payment.Status);
        await repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // Delivery is at-least-once: a replay of the same cancellation must not throw on an already
    // RefundOwed payment.
    [Fact]
    public async Task ReplayingTheSameCancellation_DoesNotThrow()
    {
        var payment = CompletedPayment();
        payment.MarkRefundOwed("booking.cancelled", DateTimeOffset.UtcNow);
        var repository = RepositoryReturning(payment);

        await new PaymentRefundOwedOnBookingCancellationHandler(repository)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
    }

    private Payment CompletedPayment()
    {
        var payment = Payment.Create(_tenant, new PaymentClientId(Guid.NewGuid()), OrderId, 10000, "Class");
        payment.MarkCompleted("callback", DateTimeOffset.UtcNow);
        return payment;
    }

    private IPaymentRepository RepositoryReturning(Payment payment)
    {
        var repository = Substitute.For<IPaymentRepository>();
        repository.FindByOrderIdAsync(_tenant, OrderId, Arg.Any<CancellationToken>()).Returns(payment);
        return repository;
    }

    private OutboxMessage CancellationMessage() =>
        OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Booking.Domain.Events.BookingCancelled",
            JsonSerializer.Serialize(new
            {
                TenantId = new { Value = _tenant.Value },
                BookingId = new { Value = CancelledBookingId },
                ClientId = new { Value = Guid.NewGuid() },
                SlotId = new { Value = Guid.NewGuid() },
                OccurredAtUtc = DateTimeOffset.UtcNow,
                ReasonCode = "client.cancel",
            }),
            DateTimeOffset.UtcNow);
}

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

// DEC-069 (#3415) — cancelling a paid booking used to leave the money kept with nothing recording it
// was owed back. The assertion that matters is the same shape as the waitlist handler's: not "the
// handler ran", but that a REAL Payment aggregate transitioned through its own guard.
//
// ADR-0017 — the handler now reaches the money the way the ledger is addressed: the booking key resolves
// an Order by SUBJECT reference, and every settlement row against that order is what carries the
// obligation. It is the one call site that starts from a booking rather than from a provider's key.
public sealed class PaymentRefundOwedOnBookingCancellationHandlerTests
{
    private static readonly DateTimeOffset Settled = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);
    private readonly TenantId _tenant = TenantId.New();
    private static readonly Guid CancelledBookingId = Guid.NewGuid();
    private static readonly string SubjectRef = BookingPaymentOrderId.For(CancelledBookingId);

    private readonly PaymentClientId _client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private readonly Order _order;

    public PaymentRefundOwedOnBookingCancellationHandlerTests()
        => _order = Order.Create(_tenant, ConnectionOwner.Studio(_tenant), _client, SubjectRef, 10000, "Class", DateTimeOffset.UtcNow);

    [Fact]
    public async Task CompletedPayment_TransitionsToRefundOwed()
    {
        var payment = CompletedPayment();
        var (payments, orders) = RepositoriesReturning(payment);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
        await payments.Received(1).TrySaveConcurrentlyAsync(payment, Arg.Any<CancellationToken>());
    }

    // #7385 / DEC-236 item 5 — leaving a class that was moved online is a cancellation like any other to the money: the full settled amount is owed
    // back, because this handler asks nothing of the reason.
    [Fact]
    public async Task ACancellationBecauseTheClassMovedOnline_OwesTheWholeSettlementBack()
    {
        var payment = CompletedPayment();
        var (payments, orders) = RepositoriesReturning(payment);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(FlowOS.Modules.Booking.Domain.Entities.BookingCancellationReasons.MovedOnline), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
    }

    [Fact]
    public async Task AcceptedPayment_TransitionsToRefundOwed()
    {
        var payment = NewPayment();
        payment.Accept("cash", DateTimeOffset.UtcNow);
        var (payments, orders) = RepositoriesReturning(payment);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
    }

    // #3443 — the reschedule shape, and the reason "an order exists for this booking" is the wrong
    // question. RescheduleClient moves the order onto the successor booking and THEN cancels the original,
    // so this handler runs against an order that still lists the cancelled key (append-only trail) but no
    // longer stands for it. Owing the money back here would put a phantom refund on the host's money view
    // for every move — of money the studio is legitimately holding for a class the student is attending.
    [Fact]
    public async Task OrderAlreadyRepointedToASuccessorBooking_OwesNothing()
    {
        var payment = CompletedPayment();
        var (payments, orders) = RepositoriesReturning(payment);
        _order.RepointSubject(BookingPaymentOrderId.For(Guid.NewGuid()), 10000, "Class", DateTimeOffset.UtcNow);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, payment.Status);
        await payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // ...and the control: the very same order, cancelled while it still stands for this booking, DOES owe.
    // Without this pair the guard above would pass just as well if the handler had stopped working at all.
    [Fact]
    public async Task OrderRepointedAndThenBackToThisBooking_StillOwes()
    {
        var payment = CompletedPayment();
        var (payments, orders) = RepositoriesReturning(payment);
        _order.RepointSubject(BookingPaymentOrderId.For(Guid.NewGuid()), 10000, "Class", DateTimeOffset.UtcNow);
        _order.RepointSubject(SubjectRef, 10000, "Class", DateTimeOffset.UtcNow);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
    }

    // DEC-274 item 2 (#7474) — cancelled after the window: the payment is kept, so nothing is owed back.
    // The pair with the first test of this file (the same settled order, owing) is what proves the skip
    // is the flag's doing and not the handler having stopped working.
    [Fact]
    public async Task CancelledAfterTheWindow_WithoutRefund_OwesNothing()
    {
        var payment = CompletedPayment();
        var (payments, orders) = RepositoriesReturning(payment);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(withoutRefund: true), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, payment.Status);
        await payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // #7486 / DEC-277 item 5 — the merge of two clients cancelled the duplicate of a class the person is still coming to: the payment is kept (the merge step moves it onto the
    // booking that stays), so nothing is owed back. The first test of this file (the same settled order, owing, under an ordinary reason) is the control: the skip is the
    // reason code's doing and not the handler having stopped working.
    [Fact]
    public async Task ACancellationBecauseOfAClientMerge_KeepsThePayment_AndOwesNothing()
    {
        var payment = CompletedPayment();
        var (payments, orders) = RepositoriesReturning(payment);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(reasonCode: "merge_duplicate"), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, payment.Status);
        await payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // An order nothing ever settled is voided for ANY cancellation, the merge's included: it must not be left as a debt nobody owes.
    [Fact]
    public async Task ACancellationBecauseOfAClientMerge_StillVoidsAnOrderNothingSettled()
    {
        var (payments, orders) = RepositoriesReturning();

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(reasonCode: "merge_duplicate"), CancellationToken.None);

        Assert.True(_order.IsVoided);
    }

    // DEC-405 / #10302 — the person cancelling the class chose a one-class membership (1) or a move (2): the money
    // is kept and becomes that, so nothing is owed back. Outcome 0 (refund) and no choice owe it, as before.
    [Theory]
    [InlineData(1, PaymentStatus.Completed)]
    [InlineData(2, PaymentStatus.Completed)]
    [InlineData(0, PaymentStatus.RefundOwed)]
    [InlineData(null, PaymentStatus.RefundOwed)]
    public async Task ClassCancelled_OwesTheMoneyOnlyForARefundOutcome(int? outcome, PaymentStatus expected)
    {
        var payment = CompletedPayment();
        var (payments, orders) = RepositoriesReturning(payment);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(reasonCode: "class_cancelled", classCancelOutcome: outcome), CancellationToken.None);

        Assert.Equal(expected, payment.Status);
    }

    // No order ever existed for this booking (unpaid, or a trial) — nothing to owe back, and no save.
    [Fact]
    public async Task NoLinkedOrder_DoesNothing()
    {
        var payments = Substitute.For<IPaymentRepository>();
        var orders = Substitute.For<IOrderRepository>();
        orders.FindBySubjectRefAsync(_tenant, SubjectRef, Arg.Any<CancellationToken>()).Returns((Order?)null);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        await payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // An order with no settlement row against it — a host-added participant nobody has recorded a payment
    // for yet. #3684 — no money was ever collected, so the obligation is gone entirely: void it.
    [Fact]
    public async Task OrderWithNoSettlement_VoidsTheOrder()
    {
        var (payments, orders) = RepositoriesReturning();

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.True(_order.IsVoided);
        await orders.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // A Pending payment (never completed) has no money to owe back. #3684 — the live regression: the
    // order still owes on its own, so cancelling the booking must void it rather than leave the debt
    // (and its Pending checkout) alive.
    [Fact]
    public async Task PendingPayment_VoidsTheOrder()
    {
        var payment = NewPayment();
        var (payments, orders) = RepositoriesReturning(payment);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.Pending, payment.Status);
        Assert.True(_order.IsVoided);
        await orders.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // ADR-0017 — an order can carry more than one settled row (a part-payment, a carried-forward receipt),
    // and cancelling the booking owes back every one of them. Under the old one-row shape this case could
    // not be expressed, so nothing tested it.
    [Fact]
    public async Task EverySettledRowOnTheOrder_TransitionsToRefundOwed()
    {
        var first = CompletedPayment();
        var second = NewPayment("booking-abc-second");
        second.Accept("cash", DateTimeOffset.UtcNow);
        var (payments, orders) = RepositoriesReturning(first, second);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, first.Status);
        Assert.Equal(PaymentStatus.RefundOwed, second.Status);
    }

    // ADR-0017 / #3444 — a Comp (or WriteOff) row settled the order with no money changing hands. Flagging
    // it RefundOwed would tell the host to hand back money nobody ever collected — assuming the full order
    // price rather than what was actually received.
    [Fact]
    public async Task CompRow_IsNotFlaggedRefundOwed()
    {
        var charge = CompletedPayment();
        var comp = CompPayment("booking-comp-second");
        var (payments, orders) = RepositoriesReturning(charge, comp);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, charge.Status);
        Assert.Equal(PaymentStatus.Accepted, comp.Status);
    }

    // A settlement made up ENTIRELY of comp/write-off rows owed nothing back in the first place — and
    // #3684's void branch must also leave it alone: the order is already correctly closed by the comp,
    // which is a different fact than "nothing was ever collected".
    [Fact]
    public async Task OnlyCompRows_DoesNothing()
    {
        var comp = CompPayment();
        var (payments, orders) = RepositoriesReturning(comp);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.Accepted, comp.Status);
        Assert.False(_order.IsVoided);
        await orders.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // Delivery is at-least-once: a replay of the same cancellation must not throw on an already
    // RefundOwed payment.
    [Fact]
    public async Task ReplayingTheSameCancellation_DoesNotThrow()
    {
        var payment = CompletedPayment();
        payment.MarkRefundOwed("booking.cancelled", DateTimeOffset.UtcNow);
        var (payments, orders) = RepositoriesReturning(payment);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
    }

    // #3684 — delivery is at-least-once: a replay of the same cancellation against an order already
    // voided must not throw.
    [Fact]
    public async Task ReplayingAVoid_DoesNotThrow()
    {
        var payment = NewPayment();
        var (payments, orders) = RepositoriesReturning(payment);
        _order.Void([], "booking.cancelled", DateTimeOffset.UtcNow);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.True(_order.IsVoided);
    }

    // #11684 — the charge was already returned in full when the booking was cancelled: nothing is owed, and «Повернути» must not appear for a return of 0 ₴.
    [Fact]
    public async Task AChargeAlreadyReturnedInFull_IsNotMarkedRefundOwed()
    {
        var payment = CompletedPayment();
        var returned = Payment.CreateRecordedRefund(_tenant, _order.Id, payment, 10000, $"{SubjectRef}:refund:earlier", "host_recorded", "host-1", Settled);
        var (payments, orders) = RepositoriesReturning(payment, returned);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, payment.Status);
        await payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // The control: a charge returned only in part still has a remainder, so it is owed back.
    [Fact]
    public async Task AChargeReturnedOnlyInPart_IsStillMarkedRefundOwed()
    {
        var payment = CompletedPayment();
        var returned = Payment.CreateRecordedRefund(_tenant, _order.Id, payment, 4000, $"{SubjectRef}:refund:earlier", "host_recorded", "host-1", Settled);
        var (payments, orders) = RepositoriesReturning(payment, returned);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
    }

    private Payment NewPayment(string? providerOrderRef = null)
        => Payment.Create(_tenant, _order.Id, _client, providerOrderRef ?? SubjectRef, 10000, "Class");

    // A comp settles the order with no money changing hands (ADR-0017) — accepted, but never a candidate
    // to owe back.
    private Payment CompPayment(string? providerOrderRef = null)
    {
        var payment = Payment.Create(_tenant, _order.Id, _client, providerOrderRef ?? SubjectRef, 10000, "Class",
            SettlementKind.Comp);
        payment.Accept("comp", DateTimeOffset.UtcNow);
        return payment;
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
        payments.TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);
        return (payments, orders);
    }

    // The settle handler with no refund rail registered: it refuses after reading the payment, which is what the
    // tests below observe (and what a cash row or an unsupported rail does in production).
    private static FlowOS.Modules.Payments.Application.Commands.SettleRefundHandler NoProviderSettle(IPaymentRepository payments, IOrderRepository orders) =>
        new(payments, orders, Substitute.For<FlowOS.Modules.Payments.Application.Security.IRefundProviderRegistry>());

    // DEC-405 / D50-S2 — a class the host cancelled is refunded by itself; a person's own cancellation is not.
    [Theory]
    [InlineData("class_cancelled", true)]
    [InlineData("cancelled_by_space", true)] // #12188 / D52-X65 item 2 — the space cancelled one booking: «повернемо», by itself
    [InlineData("client.cancel", false)]
    public async Task OnlyAHostCancelledClass_AsksTheProviderToRefundAtOnce(string reasonCode, bool asked)
    {
        var payment = CompletedPayment();
        var (payments, orders) = RepositoriesReturning(payment);
        payments.FindAsync(payment.Id, _tenant, Arg.Any<CancellationToken>()).Returns(payment);
        payments.FindOrderIdAsync(payment.Id, _tenant, Arg.Any<CancellationToken>()).Returns(payment.OrderId); // #12069: read before the order's lock

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(reasonCode: reasonCode), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
        if (asked)
            await payments.Received(1).FindAsync(payment.Id, _tenant, Arg.Any<CancellationToken>());
        else
            await payments.DidNotReceive().FindAsync(Arg.Any<PaymentId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    // #10905 (audit M10) — a row whose RefundOwed write lost a concurrency race still READS RefundOwed in memory, so the automatic refund after a
    // class cancellation ran against a row that was Completed in the store and logged that it «stays RefundOwed for the host». Only a row that really
    // stands RefundOwed in the store is refunded: here the winner had already refunded it, so nothing is asked of the provider.
    [Fact]
    public async Task ARowThatLostItsRace_AndWasRefundedByTheWinner_IsNotRefundedAgain()
    {
        var payment = CompletedPayment();
        var (payments, orders) = RepositoriesReturning(payment);
        payments.TrySaveConcurrentlyAsync(payment, Arg.Any<CancellationToken>()).Returns(false);
        var refundedByTheWinner = CompletedPayment();
        refundedByTheWinner.MarkRefunded("booking.cancelled", Settled);
        payments.FindAsync(payment.Id, _tenant, Arg.Any<CancellationToken>()).Returns(refundedByTheWinner);
        payments.FindOrderIdAsync(payment.Id, _tenant, Arg.Any<CancellationToken>()).Returns(payment.OrderId); // #12069: read before the order's lock

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(reasonCode: "class_cancelled"), CancellationToken.None);

        await payments.Received(1).FindAsync(payment.Id, _tenant, Arg.Any<CancellationToken>());
        await orders.DidNotReceive().FindAsync(Arg.Any<OrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
        Assert.Equal(PaymentStatus.Refunded, refundedByTheWinner.Status);
    }

    // Tesseract's review of #10918 — a row that loses its race twice used to throw out of the loop and skip the automatic refund of the rows already
    // recorded before it, which a redelivery never selects again. They are refunded first, and the failure is rethrown afterwards so the outbox retries.
    [Fact]
    public async Task ARowThatLosesItsRaceTwice_DoesNotStopTheAutomaticRefundOfTheRowsRecordedBeforeIt_AndStillThrows()
    {
        var first = CompletedPayment();
        var second = NewPayment("booking-abc-second");
        second.Accept("cash", Settled);
        var (payments, orders) = RepositoriesReturning(first, second);
        payments.TrySaveConcurrentlyAsync(second, Arg.Any<CancellationToken>()).Returns(false);
        payments.FindAsync(second.Id, _tenant, Arg.Any<CancellationToken>()).Returns(CompletedPayment());
        payments.FindOrderIdAsync(second.Id, _tenant, Arg.Any<CancellationToken>()).Returns(second.OrderId); // #12069: read before the order's lock
        payments.FindAsync(first.Id, _tenant, Arg.Any<CancellationToken>()).Returns(first);
        payments.FindOrderIdAsync(first.Id, _tenant, Arg.Any<CancellationToken>()).Returns(first.OrderId); // #12069: read before the order's lock
        payments.TrySaveConcurrentlyAsync(Arg.Is<Payment>(p => !ReferenceEquals(p, first) && !ReferenceEquals(p, second)), Arg.Any<CancellationToken>()).Returns(false);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
                .HandleAsync(CancellationMessage(reasonCode: "class_cancelled"), CancellationToken.None));

        Assert.Equal("payment.concurrent_modification", error.Message);
        Assert.Equal(PaymentStatus.RefundOwed, first.Status);
        await payments.Received(1).FindAsync(first.Id, _tenant, Arg.Any<CancellationToken>());
    }

    private OutboxMessage CancellationMessage(string reasonCode = "client.cancel", bool withoutRefund = false, int? classCancelOutcome = null) =>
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
                ReasonCode = reasonCode,
                WithoutRefund = withoutRefund,
                ClassCancelOutcome = classCancelOutcome,
            }),
            DateTimeOffset.UtcNow);

    // #6311 / DEC-119 — a venue-less booking's cancellation serializes TenantId as JSON null. Payments is
    // tenant-required, no order was ever provisioned for such a booking, so there is nothing to owe back:
    // the handler returns, touching no repository. The event is the REAL one a venue-less booking raises.
    [Fact]
    public async Task VenuelessCancellation_OwesNothing_AndDoesNotThrow()
    {
        var (payments, orders) = RepositoriesReturning();
        var venueless = OutboxMessage.For(
            null,
            "FlowOS.Modules.Booking.Domain.Events.BookingCancelled",
            JsonSerializer.Serialize(new FlowOS.Modules.Booking.Domain.Events.BookingCancelled(
                null, FlowOS.Modules.Booking.Domain.ValueObjects.BookingId.New(), FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject.OfActor(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New()), new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(Guid.NewGuid()), DateTimeOffset.UtcNow, "slot_owner_cancelled")),
            DateTimeOffset.UtcNow);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(venueless, CancellationToken.None);

        await orders.DidNotReceiveWithAnyArgs().FindBySubjectRefAsync(default, default!, default);
    }

    // #12298 — cancelled while the difference of a cheaper class is still owed: the whole charge is owed now, and the order is not voided under it.
    [Fact]
    public async Task ACancellationWhileTheDifferenceIsStillOwed_OwesTheWholeCharge()
    {
        var payment = CompletedPayment();
        payment.MarkRefundOwed(RefundOwedReason.TransferDifference, Settled, 4000);
        var (payments, orders) = RepositoriesReturning(payment);

        await new PaymentRefundOwedOnBookingCancellationHandler(payments, orders, NoProviderSettle(payments, orders), NullLogger<PaymentRefundOwedOnBookingCancellationHandler>.Instance)
            .HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
        Assert.Equal(10000, payment.RefundDueKopecks);
        Assert.False(_order.IsVoided);
        await payments.Received(1).TrySaveConcurrentlyAsync(payment, Arg.Any<CancellationToken>());
    }
}

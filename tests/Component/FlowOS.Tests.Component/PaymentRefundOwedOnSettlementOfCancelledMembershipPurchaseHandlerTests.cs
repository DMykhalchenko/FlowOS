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

// #8657 (AUD-MEMB-006), layer 2/2 — owner ruling 2026-10-27: money that lands on a membership purchase that is
// already Cancelled, while its order still stands, is recorded as RefundOwed. Layer 1
// (MembershipGrantOnSettlementOfCancelledPurchaseTests) pinned that the grant handler alone leaves the payment Completed.
//
// Each assertion that a payment becomes RefundOwed has a control beside it that changes ONE thing — the purchase's
// status, the order's voided flag, the kind of money — because "RefundOwed" is satisfiable by a handler that marks every
// settlement it sees.
public sealed class PaymentRefundOwedOnSettlementOfCancelledMembershipPurchaseHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 27, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _clientId = Guid.NewGuid();

    // The sequence from the issue: the payment ages out, the purchase is cancelled for that, and the provider's late
    // callback then completes the payment. The order is left standing on purpose (#3821 covers the voided one).
    [Fact]
    public async Task ALateCallbackAfterThePurchaseWasCancelled_WithTheOrderStanding_LeavesThePaymentRefundOwed()
    {
        var scene = Scene(cancelled: true);
        scene.Payment.Expire(Now);
        var settledAt = Now.AddMinutes(20);
        scene.Payment.MarkCompleted("late-callback", settledAt);

        await scene.Handler().HandleAsync(scene.Message(settledAt), CancellationToken.None);

        Assert.False(scene.Order.IsVoided);
        Assert.Equal(PaymentStatus.RefundOwed, scene.Payment.Status);
        Assert.Equal(RefundOwedReason.SettledAfterPurchaseCancelled, scene.Payment.RefundReason);
        Assert.Equal(settledAt, scene.Payment.RefundOwedAt);
        await scene.Payments.Received(1).TrySaveConcurrentlyAsync(scene.Payment, Arg.Any<CancellationToken>());
    }

    // THE control: the same settlement, the same handler, the purchase is still Requested. That is the grant
    // handler's case, and the money must not be called owed back.
    [Fact]
    public async Task TheSameSettlement_ForAPurchaseThatIsNotCancelled_IsLeftCompleted()
    {
        var scene = Scene(cancelled: false);
        scene.Payment.MarkCompleted("callback", Now.AddMinutes(1));

        await scene.Handler().HandleAsync(scene.Message(Now.AddMinutes(1)), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, scene.Payment.Status);
        Assert.Null(scene.Payment.RefundReason);
        await scene.Payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // A voided order is #3821's: one settlement must not be marked by two writers with two spellings.
    [Fact]
    public async Task ASettlementAgainstAVoidedOrder_IsLeftToTheVoidedOrderHandler()
    {
        var scene = Scene(cancelled: true);
        scene.Order.Void([], "membership_purchase.payment_expired", Now);
        scene.Payment.MarkCompleted("callback", Now.AddMinutes(1));

        await scene.Handler().HandleAsync(scene.Message(Now.AddMinutes(1)), CancellationToken.None);

        Assert.True(scene.Order.IsVoided);
        Assert.Equal(PaymentStatus.Completed, scene.Payment.Status);
        await scene.Payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // An order repointed at another subject pays what it covers NOW (MembershipPurchaseCancellationHandler leaves it
    // alone for the same reason), so the cancelled purchase it used to stand for is owed nothing. The control is the
    // first test: identical but for the repoint.
    [Fact]
    public async Task AnOrderNowStandingForAnotherSubject_IsNotFlagged()
    {
        var scene = Scene(cancelled: true);
        scene.Order.RepointSubject("membership-purchase:" + Guid.NewGuid(), 180000, "Another plan", Now.AddMinutes(5));
        scene.Payment.MarkCompleted("callback", Now.AddMinutes(20));

        await scene.Handler().HandleAsync(scene.Message(Now.AddMinutes(20)), CancellationToken.None);

        Assert.False(scene.Order.IsVoided);
        Assert.Equal(PaymentStatus.Completed, scene.Payment.Status);
        await scene.Payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // Cash recorded at the desk against a cancelled purchase strands a client as thoroughly as a late card callback,
    // so every settlement event is covered. Driven through the real subclass.
    [Fact]
    public async Task CashRecordedAgainstACancelledPurchase_IsOwedBackToo()
    {
        var scene = Scene(cancelled: true, SettlementKind.Cash);
        scene.Payment.Accept("cash", Now.AddMinutes(1));
        var message = OutboxMessage.For(
            _tenant,
            typeof(PaymentAccepted).FullName!,
            JsonSerializer.Serialize(new PaymentAccepted(_tenant, scene.Payment.Id, scene.Payment.ProviderOrderRef, "cash", Now.AddMinutes(1), Provider: null)),
            Now.AddMinutes(1));

        await new PaymentAcceptedOnCancelledMembershipPurchaseHandler(
                scene.Purchases, scene.Payments, scene.Orders, NullLogger<PaymentAcceptedOnCancelledMembershipPurchaseHandler>.Instance)
            .HandleAsync(message, CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, scene.Payment.Status);
    }

    // A Comp or WriteOff settles with NOTHING changing hands; owing it back would invent a debt to the client.
    [Theory]
    [InlineData(SettlementKind.Comp)]
    [InlineData(SettlementKind.WriteOff)]
    public async Task AKindThatMovedNoMoney_IsNotOwedBack(SettlementKind kind)
    {
        var scene = Scene(cancelled: true, kind, amountKopecks: 0);
        scene.Payment.Accept("comp", Now.AddMinutes(1));

        await scene.Handler().HandleAsync(scene.Message(Now.AddMinutes(1)), CancellationToken.None);

        Assert.Equal(PaymentStatus.Accepted, scene.Payment.Status);
    }

    // At-least-once delivery: the same event twice. The second must reach MarkRefundOwed's own guard without
    // throwing (a throwing outbox handler jams its row's retries), and must not restamp the date.
    [Fact]
    public async Task ARedeliveredEvent_IsANoOp_AndDoesNotThrow()
    {
        var scene = Scene(cancelled: true);
        scene.Payment.MarkCompleted("callback", Now.AddMinutes(1));
        var handler = scene.Handler();
        var message = scene.Message(Now.AddMinutes(1));

        await handler.HandleAsync(message, CancellationToken.None);
        var owedAt = scene.Payment.RefundOwedAt;
        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundOwed, scene.Payment.Status);
        Assert.Equal(owedAt, scene.Payment.RefundOwedAt);
        await scene.Payments.Received(1).TrySaveConcurrentlyAsync(scene.Payment, Arg.Any<CancellationToken>());
    }

    // Every consumer sees every payment. A booking payment is "not mine", and the purchases are never consulted.
    [Fact]
    public async Task APaymentThatIsNotForAMembershipPurchase_IsIgnoredWithoutReadingAnything()
    {
        var scene = Scene(cancelled: true);
        scene.Payment.MarkCompleted("callback", Now.AddMinutes(1));
        var message = OutboxMessage.For(
            _tenant,
            typeof(PaymentCompleted).FullName!,
            JsonSerializer.Serialize(new PaymentCompleted(_tenant, scene.Payment.Id, "booking:" + Guid.NewGuid(), Now.AddMinutes(1))),
            Now.AddMinutes(1));

        await scene.Handler().HandleAsync(message, CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, scene.Payment.Status);
        await scene.Purchases.DidNotReceive().FindAsync(Arg.Any<MembershipPurchaseId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    // The wiring, which is the one part that can silently do NOTHING: every test above calls HandleAsync directly, so a
    // typo in an EventType would leave them green while OutboxDrainer finds no subscriber and stamps the row handled.
    [Fact]
    public void EachSubclass_DeclaresTheRealEventTypeItIsRegisteredFor()
    {
        var scene = Scene(cancelled: true);
        var (p, pay, o) = (scene.Purchases, scene.Payments, scene.Orders);

        Assert.Equal(
            typeof(PaymentCompleted).FullName,
            new PaymentCompletedOnCancelledMembershipPurchaseHandler(p, pay, o, NullLogger<PaymentCompletedOnCancelledMembershipPurchaseHandler>.Instance).EventType);
        Assert.Equal(
            typeof(PaymentAccepted).FullName,
            new PaymentAcceptedOnCancelledMembershipPurchaseHandler(p, pay, o, NullLogger<PaymentAcceptedOnCancelledMembershipPurchaseHandler>.Instance).EventType);
        Assert.Equal(
            typeof(MonobankPaymentCompleted).FullName,
            new MonobankPaymentCompletedOnCancelledMembershipPurchaseHandler(p, pay, o, NullLogger<MonobankPaymentCompletedOnCancelledMembershipPurchaseHandler>.Instance).EventType);
        Assert.Equal(
            typeof(PosChargeCompleted).FullName,
            new PosChargeCompletedOnCancelledMembershipPurchaseHandler(p, pay, o, NullLogger<PosChargeCompletedOnCancelledMembershipPurchaseHandler>.Instance).EventType);
    }

    private Scenario Scene(bool cancelled, SettlementKind kind = SettlementKind.Charge, long amountKopecks = 180000)
    {
        var plan = MembershipPlan.Create(_tenant, "Безліміт на місяць", 0, true, 30, priceKopecks: 180000, coversIndividualSessions: false);
        var purchase = MembershipPurchase.Request(plan, new MembershipClientId(_clientId), Now);
        if (cancelled)
            purchase.Cancel("membership_purchase.payment_expired", Now.AddMinutes(15));

        var providerRef = MembershipPurchaseOrderId.For(purchase.Id.Value);
        var order = Order.Create(
            _tenant, ConnectionOwner.Studio(_tenant), PaymentClientId.ForCrmClient(_clientId), providerRef, 180000, purchase.PlanName, Now);
        var payment = Payment.Create(
            _tenant, order.Id, PaymentClientId.ForCrmClient(_clientId), providerRef, amountKopecks, purchase.PlanName, kind);

        var purchases = Substitute.For<IMembershipPurchaseRepository>();
        purchases.FindAsync(purchase.Id, _tenant, Arg.Any<CancellationToken>()).Returns(purchase);
        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(payment.Id, _tenant, Arg.Any<CancellationToken>()).Returns(payment);
        payments.TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);
        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(order.Id, _tenant, Arg.Any<CancellationToken>()).Returns(order);

        return new Scenario(_tenant, purchases, payments, orders, order, payment);
    }

    private sealed record Scenario(
        TenantId Tenant,
        IMembershipPurchaseRepository Purchases,
        IPaymentRepository Payments,
        IOrderRepository Orders,
        Order Order,
        Payment Payment)
    {
        public PaymentCompletedOnCancelledMembershipPurchaseHandler Handler() =>
            new(Purchases, Payments, Orders, NullLogger<PaymentCompletedOnCancelledMembershipPurchaseHandler>.Instance);

        public OutboxMessage Message(DateTimeOffset occurredAt) =>
            OutboxMessage.For(
                Tenant,
                typeof(PaymentCompleted).FullName!,
                JsonSerializer.Serialize(new PaymentCompleted(Tenant, Payment.Id, Payment.ProviderOrderRef, occurredAt)),
                occurredAt);
    }
}

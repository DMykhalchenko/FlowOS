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

// #6426 — owner ruling on #6359 («Должен быть повтор»): a declined in-person or online charge on a
// membership purchase no longer cancels on the refusal itself. MembershipPurchaseOnAbandonmentLapsedHandler
// subscribes PaymentAbandonmentLapsed (the grace window running out with no successful retry) instead,
// replacing the three refusal-triggered handlers (#3830/#3738) that used to cancel the instant
// PosChargeFailed/MonobankPaymentFailed/PaymentFailed arrived — cancelling on the refusal itself would void
// the order, and a voided order reads as settled, refusing the very retry this exists to allow with
// payment.order_already_settled.
//
// Payloads are produced by SERIALIZING THE REAL event rather than hand-writing the JSON the handler
// expects: a fixture shaped to its own decoder stays green through a rename that breaks the live drain.
// Each cancellation case asserts the ORDER too, never only the purchase status — the fifth recurrence of
// "cancelled thing, live Order" (#3674/#3684/#3671/#3642).
public sealed class MembershipPurchaseCancellationOnAbandonmentLapseTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _clientId = Guid.NewGuid();

    public static TheoryData<PaymentProvider?> Providers => new()
    {
        PaymentProvider.Monobank, PaymentProvider.PrivatBankTerminal, (PaymentProvider?)null,
    };

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task RequestedPurchase_IsCancelled_WhenTheGraceWindowLapsesWithNoRetry(PaymentProvider? provider)
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);

        await Handler(purchase, order, []).HandleAsync(Message(purchase, provider), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
        Assert.Equal("membership_purchase.payment_failed", purchase.CancellationReason);
    }

    [Fact]
    public async Task CancelledPurchase_LeavesItsOrderVoided_NotLive()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);

        await Handler(purchase, order, []).HandleAsync(Message(purchase, PaymentProvider.Monobank), CancellationToken.None);

        Assert.True(order.IsVoided);
        Assert.Equal(0, order.OutstandingKopecks([]));
    }

    // The control for the assertion above: the very same order, untouched, is live and outstanding — so
    // "voided" cannot pass on an order that was born that way.
    [Fact]
    public void ControlUntouchedOrderIsLiveAndOutstanding()
    {
        var order = OrderFor(Purchase());

        Assert.False(order.IsVoided);
        Assert.Equal(180000, order.OutstandingKopecks([]));
    }

    // #6426's whole point: a retry is still Pending on the same order when THIS attempt's lapse drains —
    // the desk pressed the terminal again before the 30-minute grace ran out. Cancelling now would strand
    // that retry: Order.Void would refuse once it settles, or a slower drain order would let the retry's
    // own eventual success land on an already-cancelled purchase.
    [Fact]
    public async Task RequestedPurchase_IsLeftOpen_WhenARetryAttemptIsStillPending()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);
        var pendingRetry = Payment.Create(
            _tenant, order.Id, PaymentClientId.ForCrmClient(_clientId),
            LiqPayAttemptReference.NewRetryRef(MembershipPurchaseOrderId.For(purchase.Id.Value)),
            180000, purchase.PlanName, provider: PaymentProvider.Monobank);

        await Handler(purchase, order, [pendingRetry])
            .HandleAsync(Message(purchase, PaymentProvider.Monobank), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Requested, purchase.Status);
        Assert.False(order.IsVoided);
    }

    // And the other half of the same race: a retry already SETTLED the order by the time this attempt's
    // own lapse drains (at-least-once delivery gives no ordering guarantee between the two outcomes). The
    // purchase must not be cancelled out from under a client who already paid.
    [Fact]
    public async Task RequestedPurchase_IsLeftOpen_WhenTheOrderIsAlreadySettled()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);
        var settled = Payment.Create(
            _tenant, order.Id, PaymentClientId.ForCrmClient(_clientId),
            LiqPayAttemptReference.NewRetryRef(MembershipPurchaseOrderId.For(purchase.Id.Value)),
            180000, purchase.PlanName, provider: PaymentProvider.Monobank);
        settled.MarkCompleted("cb", DateTimeOffset.UtcNow);

        await Handler(purchase, order, [settled])
            .HandleAsync(Message(purchase, PaymentProvider.Monobank), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Requested, purchase.Status);
        Assert.False(order.IsVoided);
    }

    // A provider ref is not a subject ref: every attempt minted after the previous one aged past Pending
    // carries a ":retry:<hex>" suffix. A parser that read the whole ref would call a retry's own eventual
    // lapse "not mine" and leave the purchase Requested forever — the same silent family as #3819/#3822.
    // Unlike before #6426, this is no longer a purely theoretical ref-parsing guard: a retry lapsing with
    // no OTHER sibling in flight and an unsettled order is exactly the ordinary, reachable end state a
    // desk retry that also fails produces.
    [Fact]
    public async Task ALapseOnARetryAttempt_StillCancelsThePurchase()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);
        var retryRef = LiqPayAttemptReference.NewRetryRef(MembershipPurchaseOrderId.For(purchase.Id.Value));

        await Handler(purchase, order, [])
            .HandleAsync(Message(purchase, PaymentProvider.Monobank, retryRef), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
        Assert.True(order.IsVoided);
    }

    // The control the case above is worthless without: a permissive parser is the WORSE bug. A booking's
    // ref — retry suffix and all — must still read as "not mine", and the purchase must not be touched.
    [Fact]
    public async Task ALapseOnABookingsPayment_IsStillNotMine()
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);
        var purchases = PurchaseRepository(purchase);
        var foreignRef = LiqPayAttemptReference.NewRetryRef(BookingPaymentOrderId.For(Guid.NewGuid()));

        await Handler(purchase, order, [], purchases)
            .HandleAsync(Message(purchase, PaymentProvider.Monobank, foreignRef), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Requested, purchase.Status);
        Assert.False(order.IsVoided);
        await purchases.DidNotReceive().FindAsync(Arg.Any<MembershipPurchaseId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    // A late or duplicate lapse after the money landed by another route is ordinary traffic under
    // at-least-once delivery — a client can hold a completed purchase while a stale lapse sweep still
    // fires for the row that failed before the success arrived. MembershipPurchase.Cancel THROWS on a
    // completed purchase, so the handler must honour that as a no-op rather than jamming the outbox row's
    // retries forever.
    [Fact]
    public async Task CompletedPurchase_IsUntouchedByALateLapse()
    {
        var purchase = Purchase();
        purchase.Complete(new MembershipId(Guid.NewGuid()), DateTimeOffset.UtcNow);
        var order = OrderFor(purchase);

        await Handler(purchase, order, []).HandleAsync(Message(purchase, PaymentProvider.Monobank), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Completed, purchase.Status);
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

    private OutboxMessage Message(MembershipPurchase purchase, PaymentProvider? provider, string? providerOrderRef = null)
    {
        var orderId = providerOrderRef ?? MembershipPurchaseOrderId.For(purchase.Id.Value);
        return OutboxMessage.For(
            _tenant,
            typeof(PaymentAbandonmentLapsed).FullName!,
            JsonSerializer.Serialize(new PaymentAbandonmentLapsed(_tenant, PaymentId.New(), orderId, DateTimeOffset.UtcNow, provider)),
            DateTimeOffset.UtcNow);
    }

    private MembershipPurchaseOnAbandonmentLapsedHandler Handler(
        MembershipPurchase purchase,
        Order? order,
        IReadOnlyList<Payment> attempts,
        IMembershipPurchaseRepository? purchases = null)
    {
        purchases ??= PurchaseRepository(purchase);

        // Keyed on the purchase's SUBJECT REF, not Arg.Any: a stub answering every ref would return the
        // order even if the handler looked it up by the raw provider ref, so the retry cases below would
        // assert a voided order without proving the ref was parsed at all.
        var orders = Substitute.For<IOrderRepository>();
        orders.FindBySubjectRefAsync(
                _tenant, MembershipPurchaseOrderId.For(purchase.Id.Value), Arg.Any<CancellationToken>())
            .Returns(order);

        var payments = Substitute.For<IPaymentRepository>();
        payments.GetByOrderAsync(Arg.Any<OrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(attempts);

        return new MembershipPurchaseOnAbandonmentLapsedHandler(
            purchases, orders, payments, NullLogger<MembershipPurchaseOnAbandonmentLapsedHandler>.Instance);
    }

    private IMembershipPurchaseRepository PurchaseRepository(MembershipPurchase purchase)
    {
        var purchases = Substitute.For<IMembershipPurchaseRepository>();
        purchases.FindAsync(purchase.Id, _tenant, Arg.Any<CancellationToken>()).Returns(purchase);
        return purchases;
    }
}

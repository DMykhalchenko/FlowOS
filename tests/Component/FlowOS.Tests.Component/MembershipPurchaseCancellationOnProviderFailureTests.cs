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

// #3830 — the failure half of the settlement work, and the mirror of #3820. #3738 subscribed the
// cancellation to PaymentFailed and PaymentExpired only; a declined Monobank charge and a refused POS
// charge raise their own events, which reached NO subscriber — the purchase stayed Requested forever, its
// order stayed live naming a debt, and ExpireStalePaymentsCommand could not reach it (it sweeps Pending
// rows, and a refused one is Failed).
//
// Payloads are produced by SERIALIZING THE REAL events rather than hand-writing the JSON the handler
// expects: a fixture shaped to its own decoder stays green through a rename that breaks the live drain.
// Each case asserts the ORDER too, never only the purchase status — this is the fifth recurrence of
// "cancelled thing, live Order" (#3674/#3684/#3671/#3642).
public sealed class MembershipPurchaseCancellationOnProviderFailureTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _clientId = Guid.NewGuid();

    public static TheoryData<bool> BothProviders => new() { true, false };

    [Theory]
    [MemberData(nameof(BothProviders))]
    public async Task RequestedPurchase_IsCancelled_WhenTheProviderRefusesTheCharge(bool monobank)
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);

        await Handler(purchase, order, monobank).HandleAsync(Message(purchase, monobank), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
        Assert.Equal("membership_purchase.payment_failed", purchase.CancellationReason);
    }

    [Theory]
    [MemberData(nameof(BothProviders))]
    public async Task CancelledPurchase_LeavesItsOrderVoided_NotLive(bool monobank)
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);

        await Handler(purchase, order, monobank).HandleAsync(Message(purchase, monobank), CancellationToken.None);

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

    // A provider ref is not a subject ref: every attempt minted after the previous one aged past Pending
    // carries a ":retry:<hex>" suffix. A parser that read the whole ref would call a retry's refusal
    // "not mine" and leave the purchase Requested — the same silent family as #3819/#3822.
    //
    // Read this as a REF-PARSING guard and nothing more. For a membership the sequence is currently
    // unreachable end to end: a retry ref is minted only once the previous attempt is non-Pending, and by
    // then that attempt's own PaymentFailed/PaymentExpired has already cancelled the purchase — so a real
    // retry refusal lands on an already-Cancelled one. The parse is still what must not drift.
    [Theory]
    [MemberData(nameof(BothProviders))]
    public async Task ARefusalOnARetryAttempt_StillCancelsThePurchase(bool monobank)
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);
        var retryRef = LiqPayAttemptReference.NewRetryRef(MembershipPurchaseOrderId.For(purchase.Id.Value));

        await Handler(purchase, order, monobank)
            .HandleAsync(Message(purchase, monobank, retryRef), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
        Assert.True(order.IsVoided);
    }

    // The control the case above is worthless without: a permissive parser is the WORSE bug. A booking's
    // ref — retry suffix and all — must still read as "not mine", and the purchase must not be touched.
    [Theory]
    [MemberData(nameof(BothProviders))]
    public async Task ARetryAttemptOnABookingsPayment_IsStillNotMine(bool monobank)
    {
        var purchase = Purchase();
        var order = OrderFor(purchase);
        var purchases = PurchaseRepository(purchase);
        var foreignRef = LiqPayAttemptReference.NewRetryRef(BookingPaymentOrderId.For(Guid.NewGuid()));

        await Handler(purchase, order, monobank, purchases)
            .HandleAsync(Message(purchase, monobank, foreignRef), CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Requested, purchase.Status);
        Assert.False(order.IsVoided);
        await purchases.DidNotReceive().FindAsync(Arg.Any<MembershipPurchaseId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    // A late or duplicate refusal after the money landed by another route is ordinary traffic under
    // at-least-once delivery — a client can hold a completed purchase while a stale Monobank invoice is
    // finally reported declined. MembershipPurchase.Cancel THROWS on a completed purchase, so the handler
    // must honour that as a no-op rather than jamming the outbox row's retries forever.
    [Theory]
    [MemberData(nameof(BothProviders))]
    public async Task CompletedPurchase_IsUntouchedByALateRefusal(bool monobank)
    {
        var purchase = Purchase();
        purchase.Complete(new MembershipId(Guid.NewGuid()), DateTimeOffset.UtcNow);
        var order = OrderFor(purchase);

        await Handler(purchase, order, monobank).HandleAsync(Message(purchase, monobank), CancellationToken.None);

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

    private OutboxMessage Message(MembershipPurchase purchase, bool monobank, string? providerOrderRef = null)
    {
        var orderId = providerOrderRef ?? MembershipPurchaseOrderId.For(purchase.Id.Value);
        return monobank
            ? OutboxMessage.For(
                _tenant,
                "FlowOS.Modules.Payments.Domain.Events.MonobankPaymentFailed",
                JsonSerializer.Serialize(new MonobankPaymentFailed(
                    _tenant, PaymentId.New(), orderId, new MonobankInvoiceId("inv_1"), "declined", DateTimeOffset.UtcNow)),
                DateTimeOffset.UtcNow)
            : OutboxMessage.For(
                _tenant,
                "FlowOS.Modules.Payments.Domain.Events.PosChargeFailed",
                JsonSerializer.Serialize(new PosChargeFailed(
                    _tenant, PaymentId.New(), orderId, "declined", DateTimeOffset.UtcNow)),
                DateTimeOffset.UtcNow);
    }

    private MembershipPurchaseCancellationHandler Handler(
        MembershipPurchase purchase,
        Order? order,
        bool monobank,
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
        payments.GetByOrderAsync(Arg.Any<OrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns([]);

        return monobank
            ? new MembershipPurchaseOnMonobankPaymentFailedHandler(
                purchases, orders, payments, NullLogger<MembershipPurchaseOnMonobankPaymentFailedHandler>.Instance)
            : new MembershipPurchaseOnPosChargeFailedHandler(
                purchases, orders, payments, NullLogger<MembershipPurchaseOnPosChargeFailedHandler>.Instance);
    }

    private IMembershipPurchaseRepository PurchaseRepository(MembershipPurchase purchase)
    {
        var purchases = Substitute.For<IMembershipPurchaseRepository>();
        purchases.FindAsync(purchase.Id, _tenant, Arg.Any<CancellationToken>()).Returns(purchase);
        return purchases;
    }
}

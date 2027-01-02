// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components.Authorization;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// D52-X17 / D52-X17a (#11261, layer 1) — «Зарахувати» keeps a late payment only where its order is a class booking that is STILL on the roster; a cancelled booking, a voided order and every other kind of order are refused with a
// typed code, and the payment is left owed back so the host still has «Повернути». The restore of a cancelled booking and a voided order is the next layer.
public sealed class HostPaymentClientCreditTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Moment = new(2026, 11, 19, 10, 26, 0, TimeSpan.Zero);

    private sealed class Rig
    {
        public required HostPaymentClient Client { get; init; }
        public required Payment Payment { get; init; }
        public required IPaymentRepository Payments { get; init; }
        public required IOrderRepository Orders { get; init; }
    }

    private static Rig Build(string subjectRef, Func<BookingAggregate?> booking, bool voided = false, ScheduleSlot? slot = null, int confirmedInSlot = 0, MembershipPurchase? purchase = null, string voidReason = "booking.cancelled", Guid? signedInActor = null, bool pendingRefund = false, bool refundedMeanwhile = false, DiscountCoupon? coupon = null)
    {
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), subjectRef, 50000, "Йога", Moment);
        if (voided)
            order.Void([], voidReason, Moment);

        var payment = Payment.Create(Tenant, order.Id, order.ClientId, subjectRef, 50000, "Йога", provider: PaymentProvider.Monobank);
        payment.AttachMonobankInvoice(new MonobankInvoiceId("inv"), "https://pay.example/inv", Moment);
        payment.MarkFailedByMonobank("mono.decline", "{}", Moment);
        payment.LapseAfterFailure(Moment.AddMinutes(1));
        payment.MarkCompletedByMonobankAfterFailure("{}", Moment.AddMinutes(4));
        // #12069 — «Повернути» was pressed first and the provider answered Unknown, or another host refunded the row on a sheet this one still shows.
        IReadOnlyList<Payment> settlements = pendingRefund
            ? [payment, Payment.CreateRefundAttempt(Tenant, order.Id, payment, 50000, "refund-12069", "late", Moment.AddMinutes(5))]
            : [payment];
        if (refundedMeanwhile)
            payment.MarkRefunded("returned by another host", Moment.AddMinutes(6));

        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(payment.Id, Tenant, Arg.Any<CancellationToken>()).Returns(payment);
        payments.FindOrderIdAsync(payment.Id, Tenant, Arg.Any<CancellationToken>()).Returns(payment.OrderId); // #12069: read before the order's lock
        payments.TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);
        payments.GetByOrderAsync(order.Id, Tenant, Arg.Any<CancellationToken>()).Returns(settlements);
        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(order.Id, Tenant, Arg.Any<CancellationToken>()).Returns(order);
        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindAsync(Arg.Any<BookingId>(), Tenant, Arg.Any<CancellationToken>()).Returns(_ => booking());
        bookings.CountConfirmedForSlotAsync(Tenant, Arg.Any<BookingSlotId>(), Arg.Any<CancellationToken>()).Returns(confirmedInSlot);
        bookings.ExecuteUnderSlotCapacityLockAsync(Arg.Any<BookingSlotId>(), Arg.Any<Func<CancellationToken, Task<bool>>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<Func<CancellationToken, Task<bool>>>(1)(call.ArgAt<CancellationToken>(2)));
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetByIdsAsync(Tenant, Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ScheduleSlot>>(slot is null ? [] : [slot]));

        var services = new ServiceCollection();
        services.AddSingleton(payments);
        services.AddSingleton(orders);
        var coupons = Substitute.For<FlowOS.Modules.Payments.Application.Queries.IDiscountCouponRepository>();
        coupons.FindByOrderAsync(Tenant, order.Id, Arg.Any<CancellationToken>()).Returns(coupon);
        if (coupon is not null)
        {
            coupon.Redeem(order.Id, Moment);
            coupon.Release(order.Id, Moment);
        }

        services.AddSingleton(coupons);
        services.AddSingleton(bookings);
        services.AddSingleton(slots);
        var purchases = Substitute.For<IMembershipPurchaseRepository>();
        purchases.FindAsync(Arg.Any<FlowOS.Modules.Memberships.Domain.ValueObjects.MembershipPurchaseId>(), Tenant, Arg.Any<CancellationToken>()).Returns(purchase);
        services.AddSingleton(purchases);
        services.AddSingleton<TimeProvider>(new FixedClock());
        services.AddScoped<GetSlotsByIdsQueryHandler>();
        services.AddScoped<CreditLateSettlementHandler>();
        var circuit = new ServiceCollection();
        if (signedInActor is { } actor)
            circuit.AddSingleton<AuthenticationStateProvider>(new FixedAuthStateProvider(Task.FromResult(new AuthenticationState(
                new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, actor.ToString())], "test"))))));
        return new Rig { Client = new HostPaymentClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), circuit.BuildServiceProvider()), Payment = payment, Payments = payments, Orders = orders };
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Moment.AddDays(1);
    }

    private static ScheduleSlot FutureSlot(int capacity) =>
        ScheduleSlot.CreateHistoricalFixture(Tenant, "Йога", new TimeRange(Moment.AddDays(30), Moment.AddDays(30).AddHours(1)), capacity, "Yoga", null);

    private static ScheduleSlot BegunSlot() =>
        ScheduleSlot.CreateHistoricalFixture(Tenant, "Йога", new TimeRange(Moment.AddHours(-2), Moment.AddHours(-1)), 1, "Yoga", null);

    private static BookingAggregate ConfirmedBooking()
    {
        var booking = BookingAggregate.Create(
            Tenant, new BookingClientId(Guid.NewGuid()), new BookingSlotId(Guid.NewGuid()), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Moment.AddDays(30), nowUtc: Moment);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Moment);
        return booking;
    }

    [Fact]
    public async Task ABookingStillOnTheRoster_IsKept_AndThePaymentIsCompleted()
    {
        var booking = ConfirmedBooking();
        var rig = Build(BookingPaymentOrderId.For(booking.Id.Value), () => booking);

        await rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, rig.Payment.Status);
        Assert.NotNull(rig.Payment.CreditedAt);
        await rig.Payments.Received(1).TrySaveConcurrentlyAsync(rig.Payment, Arg.Any<CancellationToken>());
    }

    // #12069 layer 2 — «Зарахувати» takes the order's lock, the one every refund of the row takes, BEFORE its first tracked read of the payment: a store
    // hands back a tracked row unrefreshed, so a read before the lock would ask the row as it was before a refund the lock was waiting on committed.
    [Fact]
    public async Task TheCredit_TakesTheOrdersLock_BeforeItReadsThePayment()
    {
        var booking = ConfirmedBooking();
        var rig = Build(BookingPaymentOrderId.For(booking.Id.Value), () => booking);
        var log = new List<string>();
        rig.Orders.When(o => o.LockOrderAsync(Tenant, rig.Payment.OrderId, Arg.Any<CancellationToken>())).Do(_ => log.Add("lock"));
        rig.Payments.When(p => p.FindAsync(rig.Payment.Id, Tenant, Arg.Any<CancellationToken>())).Do(_ => log.Add("read"));
        rig.Payments.When(p => p.GetByOrderAsync(rig.Payment.OrderId, Tenant, Arg.Any<CancellationToken>())).Do(_ => log.Add("read"));

        await rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None);

        Assert.Equal("lock", log[0]);
        Assert.Equal(1, log.Count(e => e == "lock"));
        Assert.Contains("read", log);
        Assert.Equal(PaymentStatus.Completed, rig.Payment.Status);
    }

    // D52-X39b (#11551) — whoever pressed «Зарахувати» is named on the credit event; a gift issued from it records them.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheCreditEvent_NamesTheSignedInPerson_WhenThereIsOne(bool signedIn)
    {
        var booking = ConfirmedBooking();
        Guid? actor = signedIn ? Guid.NewGuid() : null;
        var rig = Build(BookingPaymentOrderId.For(booking.Id.Value), () => booking, signedInActor: actor);

        await rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None);

        var credited = Assert.Single(rig.Payment.DomainEvents.OfType<FlowOS.Modules.Payments.Domain.Events.LateSettlementCredited>());
        Assert.Equal(actor, credited.ConfirmedBy?.Value);
    }

    private static BookingAggregate CancelledBy(string reason)
    {
        var booking = ConfirmedBooking();
        booking.Cancel(Moment, Moment.AddDays(30), TimeSpan.FromHours(2), reason);
        return booking;
    }

    // Layer 2 (D52-X17a): a booking the failed payment's lapse cancelled is given back and its voided order reopened — a future class only with a free seat, a begun class without a seat check.
    [Fact]
    public async Task ABookingTheLapseCancelled_IsGivenBack_WithTheVoidedOrder_WhenTheSeatIsFree()
    {
        var booking = CancelledBy("payment_failed");
        var rig = Build(BookingPaymentOrderId.For(booking.Id.Value), () => booking, voided: true, slot: FutureSlot(capacity: 2), confirmedInSlot: 1);

        await rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None);

        Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Confirmed, booking.Status);
        Assert.Equal(PaymentStatus.Completed, rig.Payment.Status);
        Assert.Contains(booking.DomainEvents, e => e is FlowOS.Modules.Booking.Domain.Events.BookingConfirmed);
    }

    // #8074 — the order comes back at its discounted amount, so the coupon that made that amount is spent again.
    [Fact]
    public async Task AVoidedOrderReopened_SpendsItsCouponAgain()
    {
        var booking = CancelledBy("payment_failed");
        var coupon = DiscountCoupon.Issue(Tenant, Guid.NewGuid(), 10, Guid.NewGuid(), Moment);
        var rig = Build(BookingPaymentOrderId.For(booking.Id.Value), () => booking, voided: true, slot: FutureSlot(capacity: 2), confirmedInSlot: 1, coupon: coupon);
        Assert.False(coupon.IsRedeemed);

        await rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None);

        Assert.True(coupon.IsRedeemed);
    }

    [Fact]
    public async Task ABookingTheLapseCancelled_IsRefused_WhenTheSeatWasTaken_AndNothingChanges()
    {
        var booking = CancelledBy("payment_failed");
        var rig = Build(BookingPaymentOrderId.For(booking.Id.Value), () => booking, voided: true, slot: FutureSlot(capacity: 2), confirmedInSlot: 2);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None));

        Assert.Equal("payment.credit_seat_taken", ex.Message);
        Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Cancelled, booking.Status);
        Assert.Equal(PaymentStatus.RefundOwed, rig.Payment.Status);
    }

    // #14124 — the individual class is one seat: the person who took it online leaves none, although the hall counts nobody.
    [Fact]
    public async Task ABookingTheLapseCancelled_IsRefused_WhenAnIndividualHybridClassWasBookedOnline()
    {
        var booking = CancelledBy("payment_failed");
        var slot = ScheduleSlot.CreateHistoricalFixture(Tenant, "Йога", new TimeRange(Moment.AddDays(30), Moment.AddDays(30).AddHours(1)), 1, "Yoga", null,
            eventType: ScheduleEventType.Individual, format: FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Hybrid, meetingLink: "https://meet.example.com/room", location: "Парк Шевченка");
        var rig = Build(BookingPaymentOrderId.For(booking.Id.Value), () => booking, voided: true, slot: slot, confirmedInSlot: 1);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None));

        Assert.Equal("payment.credit_seat_taken", ex.Message);
    }

    [Fact]
    public async Task ABookingTheLapseCancelled_OnAClassThatHasBegun_IsGivenBack_WithoutASeatCheck()
    {
        var booking = CancelledBy("payment_failed");
        var rig = Build(BookingPaymentOrderId.For(booking.Id.Value), () => booking, voided: true, slot: BegunSlot(), confirmedInSlot: 1);

        await rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None);

        Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Confirmed, booking.Status);
        Assert.Equal(PaymentStatus.Completed, rig.Payment.Status);
    }

    [Theory]
    [InlineData("client_request")]
    [InlineData("class_cancelled")]
    [InlineData("host_transfer")]
    public async Task ABookingSomeoneElseCancelled_StaysCancelled_AndThePaymentStaysOwed(string reason)
    {
        var booking = CancelledBy(reason);
        var rig = Build(BookingPaymentOrderId.For(booking.Id.Value), () => booking, voided: true, slot: FutureSlot(capacity: 5));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None));

        Assert.Equal("payment.credit_needs_live_booking", ex.Message);
        Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Cancelled, booking.Status);
        Assert.Equal(PaymentStatus.RefundOwed, rig.Payment.Status);
    }

    [Fact]
    public async Task AMissingBooking_IsRefused()
    {
        var rig = Build(BookingPaymentOrderId.For(Guid.NewGuid()), () => null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None));

        Assert.Equal("payment.credit_needs_live_booking", ex.Message);
    }

    [Theory]
    [InlineData("shop-order-1")]
    [InlineData("walk-in-1")]
    public async Task AnOrderThatIsNotAClassBooking_IsRefused_ThePaymentIsReturnedNotCredited(string subjectRef)
    {
        var rig = Build(subjectRef, () => ConfirmedBooking());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None));

        Assert.Equal("payment.credit_not_supported_for_subject", ex.Message);
        Assert.Equal(PaymentStatus.RefundOwed, rig.Payment.Status);
    }

    private static MembershipPurchase RequestedPurchase()
    {
        var plan = MembershipPlan.Create(Tenant, "8 занять", 8, false, 30, 120_000);
        return MembershipPurchase.Request(plan, FlowOS.Modules.Memberships.Domain.ValueObjects.MembershipClientId.New(), Moment);
    }

    // Layer 3 (D52-X17a): a membership purchase the lapse cancelled is reopened with its voided order, so the credit event grants the membership (MembershipOnLateSettlementCreditedHandler); any other purchase is refused.
    [Fact]
    public async Task AMembershipPurchaseTheLapseCancelled_IsReopened_WithItsOrder_AndThePaymentIsKept()
    {
        var purchase = RequestedPurchase();
        purchase.Cancel("membership_purchase.payment_failed", Moment);
        var rig = Build(MembershipPurchaseOrderId.For(purchase.Id.Value), () => null, voided: true, purchase: purchase, voidReason: "membership_purchase.payment_failed");

        await rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Requested, purchase.Status);
        Assert.Equal(PaymentStatus.Completed, rig.Payment.Status);
    }

    // #12069 — the payment is asked BEFORE anything is given back: a refund of it still in flight, or a refund that already went through, leaves
    // the cancelled booking or purchase as it was, so no seat or membership is granted against money that is going back.
    [Fact]
    public async Task ABookingTheLapseCancelled_StaysCancelled_WhileARefundOfThePaymentIsPending()
    {
        var booking = CancelledBy("payment_failed");
        var rig = Build(BookingPaymentOrderId.For(booking.Id.Value), () => booking, voided: true, slot: FutureSlot(capacity: 5), pendingRefund: true);
        booking.ClearDomainEvents();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None));

        Assert.Equal("payment.refund_already_pending", ex.Message);
        Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Cancelled, booking.Status);
        Assert.DoesNotContain(booking.DomainEvents, e => e is FlowOS.Modules.Booking.Domain.Events.BookingConfirmed);
        Assert.Equal(PaymentStatus.RefundOwed, rig.Payment.Status);
    }

    [Fact]
    public async Task ABookingTheLapseCancelled_StaysCancelled_WhenThePaymentWasRefundedMeanwhile()
    {
        var booking = CancelledBy("payment_failed");
        var rig = Build(BookingPaymentOrderId.For(booking.Id.Value), () => booking, voided: true, slot: FutureSlot(capacity: 5), refundedMeanwhile: true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None));

        Assert.Equal("payment.credit_requires_late_settlement", ex.Message);
        Assert.Equal(FlowOS.Modules.Booking.Domain.Entities.BookingStatus.Cancelled, booking.Status);
    }

    [Fact]
    public async Task AMembershipPurchaseTheLapseCancelled_StaysCancelled_WhileARefundOfThePaymentIsPending()
    {
        var purchase = RequestedPurchase();
        purchase.Cancel("membership_purchase.payment_failed", Moment);
        var rig = Build(MembershipPurchaseOrderId.For(purchase.Id.Value), () => null, voided: true, purchase: purchase, voidReason: "membership_purchase.payment_failed", pendingRefund: true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None));

        Assert.Equal("payment.refund_already_pending", ex.Message);
        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
    }

    [Fact]
    public async Task AMembershipPurchaseCancelledAnyOtherWay_IsRefused_AndThePaymentStaysOwed()
    {
        var purchase = RequestedPurchase();
        purchase.Cancel("membership_purchase.client_cancelled", Moment);
        var rig = Build(MembershipPurchaseOrderId.For(purchase.Id.Value), () => null, voided: true, purchase: purchase, voidReason: "membership_purchase.payment_failed");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None));

        Assert.Equal("payment.credit_not_supported_for_subject", ex.Message);
        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
        Assert.Equal(PaymentStatus.RefundOwed, rig.Payment.Status);
    }

    [Fact]
    public async Task ACompletedMembershipPurchase_IsRefused_ItAlreadyHoldsItsMembership()
    {
        var purchase = RequestedPurchase();
        purchase.Complete(FlowOS.Modules.Memberships.Domain.ValueObjects.MembershipId.New(), Moment);
        var rig = Build(MembershipPurchaseOrderId.For(purchase.Id.Value), () => null, purchase: purchase);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None));

        Assert.Equal("payment.credit_not_supported_for_subject", ex.Message);
        Assert.Equal(PaymentStatus.RefundOwed, rig.Payment.Status);
    }
}

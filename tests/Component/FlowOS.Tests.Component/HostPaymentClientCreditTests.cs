// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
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
    }

    private static Rig Build(string subjectRef, Func<BookingAggregate?> booking, bool voided = false)
    {
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), subjectRef, 50000, "Йога", Moment);
        if (voided)
            order.Void([], "booking.cancelled", Moment);

        var payment = Payment.Create(Tenant, order.Id, order.ClientId, subjectRef, 50000, "Йога");
        payment.AttachMonobankInvoice(new MonobankInvoiceId("inv"), "https://pay.example/inv", Moment);
        payment.MarkFailedByMonobank("mono.decline", "{}", Moment);
        payment.LapseAfterFailure(Moment.AddMinutes(1));
        payment.MarkCompletedByMonobankAfterFailure("{}", Moment.AddMinutes(4));

        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(payment.Id, Tenant, Arg.Any<CancellationToken>()).Returns(payment);
        payments.TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);
        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(order.Id, Tenant, Arg.Any<CancellationToken>()).Returns(order);
        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindAsync(Arg.Any<BookingId>(), Tenant, Arg.Any<CancellationToken>()).Returns(_ => booking());

        var services = new ServiceCollection();
        services.AddSingleton(payments);
        services.AddSingleton(orders);
        services.AddSingleton(bookings);
        services.AddScoped<CreditLateSettlementHandler>();
        return new Rig { Client = new HostPaymentClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>()), Payment = payment, Payments = payments };
    }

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

    [Fact]
    public async Task ACancelledBooking_IsRefused_AndThePaymentStaysOwed()
    {
        var booking = ConfirmedBooking();
        booking.Cancel(Moment, Moment.AddDays(30), TimeSpan.FromHours(2), "payment_failed");
        var rig = Build(BookingPaymentOrderId.For(booking.Id.Value), () => booking);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None));

        Assert.Equal("payment.credit_needs_live_booking", ex.Message);
        Assert.Equal(PaymentStatus.RefundOwed, rig.Payment.Status);
    }

    [Fact]
    public async Task AVoidedOrder_IsRefused_EvenWithALiveBooking()
    {
        var booking = ConfirmedBooking();
        var rig = Build(BookingPaymentOrderId.For(booking.Id.Value), () => booking, voided: true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None));

        Assert.Equal("payment.credit_needs_live_booking", ex.Message);
    }

    [Fact]
    public async Task AMissingBooking_IsRefused()
    {
        var rig = Build(BookingPaymentOrderId.For(Guid.NewGuid()), () => null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None));

        Assert.Equal("payment.credit_needs_live_booking", ex.Message);
    }

    [Theory]
    [InlineData("membership-purchase-" + "00000000000000000000000000000001")]
    [InlineData("shop-order-1")]
    [InlineData("walk-in-1")]
    public async Task AnOrderThatIsNotAClassBooking_IsRefused_ThePaymentIsReturnedNotCredited(string subjectRef)
    {
        var rig = Build(subjectRef, () => ConfirmedBooking());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.CreditLateSettlementAsync(Tenant.Value, rig.Payment.Id.Value, CancellationToken.None));

        Assert.Equal("payment.credit_not_supported_for_subject", ex.Message);
        Assert.Equal(PaymentStatus.RefundOwed, rig.Payment.Status);
    }
}

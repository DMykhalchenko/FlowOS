// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #12188 / D52-X65 item 2 — «Скасувати її запис»: the space cancels one booking, window-free, and the event never keeps the payment.
public class BookingCancelBySpaceTests
{
    private static readonly DateTimeOffset ClassStart = new(2026, 11, 4, 9, 0, 0, TimeSpan.Zero);

    private static BookingAggregate ConfirmedBooking()
    {
        var booked = ClassStart.AddDays(-3);
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: booked);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, booked);
        return booking;
    }

    [Fact]
    public void CancelBySpace_InsideTheParticipantsWindow_CancelsWithTheSpacesCode_AndKeepsNoPayment()
    {
        var booking = ConfirmedBooking();
        var tenMinutesBefore = ClassStart.AddMinutes(-10);

        booking.CancelBySpace(tenMinutesBefore, ClassStart);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal(BookingCancellationReasons.CancelledBySpace, booking.CancellationReasonCode);
        var cancelled = Assert.Single(booking.DomainEvents.OfType<BookingCancelled>());
        Assert.Equal(BookingCancellationReasons.CancelledBySpace, cancelled.ReasonCode);
        Assert.False(cancelled.WithoutRefund);
        Assert.False(booking.CancelledWithoutRefund);
    }

    [Fact]
    public void CancelBySpace_OnceTheClassHasBegun_IsRefused_AndChangesNothing()
    {
        var booking = ConfirmedBooking();

        var ex = Assert.Throws<InvalidOperationException>(() => booking.CancelBySpace(ClassStart, ClassStart));

        Assert.Equal("booking.class_already_started", ex.Message);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Empty(booking.DomainEvents.OfType<BookingCancelled>());
    }

    [Fact]
    public void CancelBySpace_IsIdempotent()
    {
        var booking = ConfirmedBooking();
        var before = ClassStart.AddDays(-1);

        booking.CancelBySpace(before, ClassStart);
        booking.CancelBySpace(before, ClassStart);

        Assert.Single(booking.DomainEvents.OfType<BookingCancelled>());
    }

    [Fact]
    public void TheSpacesCode_IsASystemCode_SoItStaysInTheOutboxPayload()
        => Assert.True(BookingCancellationReasons.IsSystemCode(BookingCancellationReasons.CancelledBySpace));
}

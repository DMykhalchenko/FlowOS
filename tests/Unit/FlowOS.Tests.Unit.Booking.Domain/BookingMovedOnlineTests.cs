// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #7385 / DEC-236 item 5 — a student leaves a class that was moved online after they booked it, outside the ordinary participant window.
public sealed class BookingMovedOnlineTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset ClassStart = Now.AddHours(5);

    private static BookingAggregate Confirmed(DateTimeOffset bookedAt)
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: bookedAt);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        return booking;
    }

    [Fact]
    public void ABookingMadeBeforeTheMove_CanLeave_InsideTheOrdinaryWindow_AndSaysWhy()
    {
        var booking = Confirmed(bookedAt: Now.AddDays(-2));
        booking.ClearDomainEvents();

        // Five hours before the start: a 24-hour window would refuse an ordinary cancellation.
        booking.CancelBecauseClassMovedOnline(Now, ClassStart, slotMovedOnlineAtUtc: Now.AddMinutes(-10));

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal(BookingCancellationReasons.MovedOnline, booking.CancellationReasonCode);
        var raised = Assert.Single(booking.DomainEvents.OfType<BookingCancelled>());
        Assert.Equal(BookingCancellationReasons.MovedOnline, raised.ReasonCode);
    }

    [Fact]
    public void TheOrdinaryCancellation_StillRefusesTheSameBooking_SoTheReasonIsWhatOpensTheDoor()
    {
        var booking = Confirmed(bookedAt: Now.AddDays(-2));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            booking.Cancel(Now, ClassStart, TimeSpan.FromHours(24), "changed_mind"));

        Assert.Equal("booking.cancellation_window_expired", ex.Message);
    }

    [Fact]
    public void ABookingOfAClassThatWasNeverMoved_IsRefused()
    {
        var booking = Confirmed(bookedAt: Now.AddDays(-2));

        var ex = Assert.Throws<InvalidOperationException>(() => booking.CancelBecauseClassMovedOnline(Now, ClassStart, null));

        Assert.Equal("booking.class_not_moved_online", ex.Message);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
    }

    [Fact]
    public void ABookingMadeAfterTheMove_IsRefused_ItsOwnerKnewWhatTheyBooked()
    {
        var booking = Confirmed(bookedAt: Now.AddMinutes(-5));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            booking.CancelBecauseClassMovedOnline(Now, ClassStart, slotMovedOnlineAtUtc: Now.AddMinutes(-10)));

        Assert.Equal("booking.booked_after_class_moved_online", ex.Message);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
    }

    [Fact]
    public void AClassThatHasStarted_IsRefused()
    {
        var booking = Confirmed(bookedAt: Now.AddDays(-2));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            booking.CancelBecauseClassMovedOnline(ClassStart.AddMinutes(1), ClassStart, slotMovedOnlineAtUtc: Now.AddMinutes(-10)));

        Assert.Equal("booking.class_already_started", ex.Message);
    }

    [Fact]
    public void ABookingThatWasNeverConfirmed_IsRefused()
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: Now.AddDays(-2));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            booking.CancelBecauseClassMovedOnline(Now, ClassStart, slotMovedOnlineAtUtc: Now.AddMinutes(-10)));

        Assert.Equal("booking.invalid_transition", ex.Message);
    }

    [Fact]
    public void ARepeat_IsASuccess_AndRaisesNothingTwice()
    {
        var booking = Confirmed(bookedAt: Now.AddDays(-2));
        booking.CancelBecauseClassMovedOnline(Now, ClassStart, Now.AddMinutes(-10));
        booking.ClearDomainEvents();

        booking.CancelBecauseClassMovedOnline(Now.AddMinutes(1), ClassStart, Now.AddMinutes(-10));

        Assert.Empty(booking.DomainEvents);
        Assert.Equal(Now, booking.CancelledAtUtc);
    }
}

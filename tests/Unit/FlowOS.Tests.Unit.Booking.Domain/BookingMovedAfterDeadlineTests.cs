// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Domain;

// D52-X70 (#12332): a booking the student moved after the free-cancellation deadline never opens a new refund window.
public sealed class BookingMovedAfterDeadlineTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassStart = Now.AddDays(6);
    private static readonly TimeSpan Window = TimeSpan.FromHours(4);

    private static Modules.Booking.Domain.Entities.Booking Confirmed(bool movedLate)
    {
        var booking = Modules.Booking.Domain.Entities.Booking.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            ClassStart, Now, movedAfterCancellationDeadline: movedLate);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        return booking;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheStudentsOwnCancel_BeforeTheNewDeadline_KeepsThePaymentOnlyForALateMove(bool movedLate)
    {
        var booking = Confirmed(movedLate);

        booking.Cancel(Now, ClassStart, Window, "student_cancelled", allowAfterWindowWithoutRefund: true);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal(movedLate, booking.CancelledWithoutRefund);
        Assert.Equal(movedLate, Assert.Single(booking.DomainEvents.OfType<BookingCancelled>()).WithoutRefund);
    }

    [Fact]
    public void ACancelByTheSpace_OfALateMovedBooking_IsAPlainOne()
    {
        var booking = Confirmed(movedLate: true);

        booking.Cancel(Now, ClassStart, Window, "studio_cancelled");

        Assert.False(booking.CancelledWithoutRefund);
    }

    [Fact]
    public void ALateMovedBooking_CannotBeCancelledOnceTheClassBegan()
    {
        var booking = Confirmed(movedLate: true);

        // A window of zero hours: the deadline is the start itself, which the ordinary late branch does not cover.
        var ex = Assert.Throws<InvalidOperationException>(
            () => booking.Cancel(ClassStart, ClassStart, TimeSpan.Zero, "student_cancelled", allowAfterWindowWithoutRefund: true));

        Assert.Equal("booking.class_already_started", ex.Message);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
    }
}

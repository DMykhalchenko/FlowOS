// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #7486 / DEC-277 item 5 — the duplicate of a client merge is cancelled by the merge: window-free, with a system reason code that no consumer reads as a person leaving.
public sealed class BookingMergeDuplicateTests
{
    private static readonly DateTimeOffset Now = new(2099, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private static BookingAggregate Confirmed(DateTimeOffset classStart)
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: classStart, nowUtc: Now.AddDays(-2));
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        booking.ClearDomainEvents();
        return booking;
    }

    [Fact]
    public void TheDuplicateIsCancelledWithTheSystemCode_AndIsNotAWithoutRefundCancel()
    {
        var booking = Confirmed(Now.AddHours(5));

        booking.CancelBecauseMergeDuplicate(Now);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal(BookingCancellationReasons.MergeDuplicate, booking.CancellationReasonCode);
        var cancelled = Assert.Single(booking.DomainEvents.OfType<BookingCancelled>());
        Assert.Equal(BookingCancellationReasons.MergeDuplicate, cancelled.ReasonCode);
        Assert.False(cancelled.WithoutRefund);
        Assert.True(BookingCancellationReasons.IsSystemCode(BookingCancellationReasons.MergeDuplicate));
    }

    // Window-free: the class is minutes away, where a person's own cancellation is refused or kept without a refund.
    [Fact]
    public void AClassAboutToStart_DoesNotStopTheMergeCancelling()
    {
        var booking = Confirmed(Now.AddMinutes(10));

        booking.CancelBecauseMergeDuplicate(Now);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
    }

    [Fact]
    public void ARepeat_RaisesNothingMore()
    {
        var booking = Confirmed(Now.AddHours(5));
        booking.CancelBecauseMergeDuplicate(Now);
        booking.ClearDomainEvents();

        booking.CancelBecauseMergeDuplicate(Now.AddMinutes(1));

        Assert.Empty(booking.DomainEvents);
    }

    [Fact]
    public void ABookingOfAnActor_IsNotAMergeDuplicate()
    {
        var booking = BookingAggregate.CreateForVenuelessEvent(
            PlatformActorId.New(), SlotId.New(), bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: Now.AddHours(5), nowUtc: Now.AddDays(-2));
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.CancelBecauseMergeDuplicate(Now));

        Assert.Equal("booking.merge_duplicate_needs_client", ex.Message);
    }
}

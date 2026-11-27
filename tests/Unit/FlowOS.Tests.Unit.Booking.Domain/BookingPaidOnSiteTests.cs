// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #11577 layer 3 (D52-X43a) — the teacher of a class with NO studio marks «оплачено» herself when she is paid on the spot. It is a fact on the booking, not a payment: only a HELD seat of a class with no studio
// can carry it, a studio's booking is paid through its order, and a second tap is not a second fact.
public sealed class BookingPaidOnSiteTests
{
    private static readonly DateTimeOffset Now = new(2030, 6, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassStart = Now.AddHours(10);

    private static BookingAggregate VenuelessConfirmed()
    {
        var booking = BookingAggregate.CreateForVenuelessEvent(
            PlatformActorId.New(), SlotId.New(), bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: Now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        return booking;
    }

    [Fact]
    public void AHeldSeatOfAClassWithNoStudio_CanBeMarked()
    {
        var booking = VenuelessConfirmed();

        booking.MarkPaidOnSite(Now.AddHours(1));

        Assert.Equal(Now.AddHours(1), booking.PaidOnSiteAtUtc);
    }

    [Fact]
    public void MarkingTwice_KeepsTheFirstTime()
    {
        var booking = VenuelessConfirmed();

        booking.MarkPaidOnSite(Now.AddHours(1));
        booking.MarkPaidOnSite(Now.AddHours(2));

        Assert.Equal(Now.AddHours(1), booking.PaidOnSiteAtUtc);
    }

    [Fact]
    public void TheMarkCanBeTakenBack_AndTakingBackAnUnmarkedSeatChangesNothing()
    {
        var booking = VenuelessConfirmed();
        booking.MarkPaidOnSite(Now.AddHours(1));

        booking.ClearPaidOnSite();
        booking.ClearPaidOnSite();

        Assert.Null(booking.PaidOnSiteAtUtc);
    }

    [Fact]
    public void ARequestedSeat_HoldsNothingToPayFor()
    {
        var booking = BookingAggregate.CreateForVenuelessEvent(
            PlatformActorId.New(), SlotId.New(), bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: Now);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.MarkPaidOnSite(Now));

        Assert.Equal("booking.invalid_transition", ex.Message);
        Assert.Null(booking.PaidOnSiteAtUtc);
    }

    [Fact]
    public void ACancelledSeat_CannotBeMarked()
    {
        var booking = VenuelessConfirmed();
        booking.CancelAsVenuelessParticipant(Now.AddHours(1), ClassStart, TimeSpan.FromHours(2), "student_cancelled", allowAfterWindowWithoutRefund: true);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.MarkPaidOnSite(Now.AddHours(2)));

        Assert.Equal("booking.invalid_transition", ex.Message);
    }

    [Fact]
    public void AStudiosBooking_IsPaidThroughItsOrder_NotByThisMark()
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: Now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);

        var mark = Assert.Throws<InvalidOperationException>(() => booking.MarkPaidOnSite(Now));
        var clear = Assert.Throws<InvalidOperationException>(() => booking.ClearPaidOnSite());

        Assert.Equal("booking.invalid_transition", mark.Message);
        Assert.Equal("booking.invalid_transition", clear.Message);
    }
}

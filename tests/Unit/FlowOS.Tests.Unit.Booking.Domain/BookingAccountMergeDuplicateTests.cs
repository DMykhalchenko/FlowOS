// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #8674 / DEC-137 §6 (O2) — the account merge cancels the retired person's duplicate seat: window-free, with a system code, and never for a class that has begun.
public sealed class BookingAccountMergeDuplicateTests
{
    private static readonly DateTimeOffset Now = new(2099, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private static BookingAggregate ConfirmedOfActor(DateTimeOffset classStart)
    {
        var booking = BookingAggregate.CreateForVenuelessEvent(
            PlatformActorId.New(), SlotId.New(), bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, classStart, Now.AddDays(-2));
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        booking.ClearDomainEvents();
        return booking;
    }

    [Fact]
    public void TheDuplicateIsCancelledWithTheSystemCode_ThePaymentIsNotKept()
    {
        var booking = ConfirmedOfActor(Now.AddHours(5));

        booking.CancelBecauseAccountMergeDuplicate(Now, Now.AddHours(5));

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal(BookingCancellationReasons.AccountMergeDuplicate, booking.CancellationReasonCode);
        Assert.True(BookingCancellationReasons.IsSystemCode(booking.CancellationReasonCode));
        var cancelled = Assert.Single(booking.DomainEvents.OfType<BookingCancelled>());
        Assert.Equal(BookingCancellationReasons.AccountMergeDuplicate, cancelled.ReasonCode);
        Assert.False(cancelled.WithoutRefund);
    }

    [Fact]
    public void AClassThatHasBegun_IsRefused_AndTheSeatStays()
    {
        var booking = ConfirmedOfActor(Now.AddHours(-1));

        var ex = Assert.Throws<InvalidOperationException>(() => booking.CancelBecauseAccountMergeDuplicate(Now, Now.AddHours(-1)));

        Assert.Equal("booking.class_already_started", ex.Message);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
    }

    [Fact]
    public void AClientsBooking_IsNeverAnAccountMergeDuplicate()
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: Now.AddHours(5), nowUtc: Now.AddDays(-2));
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.CancelBecauseAccountMergeDuplicate(Now, Now.AddHours(5)));

        Assert.Equal("booking.account_merge_duplicate_needs_actor", ex.Message);
    }

    [Fact]
    public void RunTwice_RaisesOneEvent()
    {
        var booking = ConfirmedOfActor(Now.AddHours(5));

        booking.CancelBecauseAccountMergeDuplicate(Now, Now.AddHours(5));
        booking.CancelBecauseAccountMergeDuplicate(Now.AddMinutes(1), Now.AddHours(5));

        Assert.Single(booking.DomainEvents.OfType<BookingCancelled>());
    }
}

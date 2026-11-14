// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #7370 / DEC-233 items 4–5 — how a person attends: the hall or the online room.
public sealed class BookingAttendanceModeTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 5, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);

    private static BookingAggregate Book(ClassFormat format, AttendanceMode? mode = null, TenantId? tenant = null)
        => BookingAggregate.Create(tenant ?? TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, Start, Now, slotFormat: format, attendanceMode: mode);

    private static BookingAggregate ConfirmedHybrid(AttendanceMode mode)
    {
        var booking = Book(ClassFormat.Hybrid, mode);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now, ClassFormat.Hybrid);
        booking.ClearDomainEvents();
        return booking;
    }

    [Fact]
    public void Ordinals_AreWrittenOutAndAppendOnly()
    {
        Assert.Equal(0, (int)AttendanceMode.InPerson);
        Assert.Equal(1, (int)AttendanceMode.Online);
        Assert.Equal(2, Enum.GetValues<AttendanceMode>().Length);
    }

    [Fact]
    public void Events_CarryTheModeByOrdinal()
    {
        var booking = Book(ClassFormat.Hybrid, AttendanceMode.Online);
        booking.Confirm(1, false, Now, ClassFormat.Hybrid);

        var created = Assert.IsType<BookingCreated>(booking.DomainEvents.First());
        var confirmed = Assert.IsType<BookingConfirmed>(booking.DomainEvents.Last());

        Assert.Equal(AttendanceMode.Online, created.AttendanceMode);
        Assert.Equal(AttendanceMode.Online, confirmed.AttendanceMode);
        Assert.Contains("\"AttendanceMode\":1", JsonSerializer.Serialize(confirmed));
    }

    [Fact]
    public void AnInPersonOnlyClass_FixesInPerson()
        => Assert.Equal(AttendanceMode.InPerson, Book(ClassFormat.InPerson).AttendanceMode);

    [Fact]
    public void AnOnlineOnlyClass_FixesOnline()
        => Assert.Equal(AttendanceMode.Online, Book(ClassFormat.Online).AttendanceMode);

    [Theory]
    [InlineData(ClassFormat.InPerson, AttendanceMode.Online)]
    [InlineData(ClassFormat.Online, AttendanceMode.InPerson)]
    public void AModeTheClassDoesNotOffer_IsRefused(ClassFormat format, AttendanceMode mode)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Book(format, mode));

        Assert.Equal("booking.attendance_mode_not_offered", ex.Message);
    }

    [Fact]
    public void AHybridClass_AsksForTheMode()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Book(ClassFormat.Hybrid));

        Assert.Equal("booking.attendance_mode_required", ex.Message);
    }

    [Theory]
    [InlineData(AttendanceMode.InPerson)]
    [InlineData(AttendanceMode.Online)]
    public void AHybridClass_TakesTheChosenMode(AttendanceMode mode)
        => Assert.Equal(mode, Book(ClassFormat.Hybrid, mode).AttendanceMode);

    [Fact]
    public void Confirm_RefusesAnInPersonBookingWhenTheHallIsFull()
    {
        var booking = Book(ClassFormat.Hybrid, AttendanceMode.InPerson);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.Confirm(0, false, Now, ClassFormat.Hybrid));

        Assert.Equal("booking.class_is_full", ex.Message);
    }

    [Fact]
    public void Confirm_NeverRefusesAnOnlineBookingOfAHybridClassForSeats()
    {
        var booking = Book(ClassFormat.Hybrid, AttendanceMode.Online);

        booking.Confirm(remainingCapacity: 0, duplicateActiveBooking: false, Now, ClassFormat.Hybrid);

        Assert.Equal(BookingStatus.Confirmed, booking.Status);
    }

    [Fact]
    public void Confirm_StillCountsSeatsOfAnOnlineOnlyClass()
    {
        var booking = Book(ClassFormat.Online);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.Confirm(0, false, Now, ClassFormat.Online));

        Assert.Equal("booking.class_is_full", ex.Message);
    }

    [Fact]
    public void WalkIn_OnAHybridClassIsInTheHall()
    {
        var booking = BookingAggregate.CreateForWalkIn(TenantId.New(), ClientId.New(), SlotId.New(), false, false, true, Now, slotFormat: ClassFormat.Hybrid);

        Assert.Equal(AttendanceMode.InPerson, booking.AttendanceMode);
    }

    [Fact]
    public void ChangeAttendanceMode_BeforeTheStart_MovesOnlineWithoutASeatAndRaisesTheEvent()
    {
        var booking = ConfirmedHybrid(AttendanceMode.InPerson);

        booking.ChangeAttendanceMode(AttendanceMode.Online, ClassFormat.Hybrid, remainingInPersonSeats: 0, Start, Now);

        Assert.Equal(AttendanceMode.Online, booking.AttendanceMode);
        var changed = Assert.IsType<BookingAttendanceModeChanged>(Assert.Single(booking.DomainEvents));
        Assert.Equal(AttendanceMode.InPerson, changed.From);
        Assert.Equal(AttendanceMode.Online, changed.To);
    }

    [Fact]
    public void ChangeAttendanceMode_ToInPerson_NeedsAHallSeat()
    {
        var booking = ConfirmedHybrid(AttendanceMode.Online);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            booking.ChangeAttendanceMode(AttendanceMode.InPerson, ClassFormat.Hybrid, remainingInPersonSeats: 0, Start, Now));

        Assert.Equal("booking.class_is_full", ex.Message);
        Assert.Equal(AttendanceMode.Online, booking.AttendanceMode);

        booking.ChangeAttendanceMode(AttendanceMode.InPerson, ClassFormat.Hybrid, remainingInPersonSeats: 1, Start, Now);
        Assert.Equal(AttendanceMode.InPerson, booking.AttendanceMode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ChangeAttendanceMode_FromTheStartOn_IsRefused(int minutesAfterStart)
    {
        var booking = ConfirmedHybrid(AttendanceMode.InPerson);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            booking.ChangeAttendanceMode(AttendanceMode.Online, ClassFormat.Hybrid, 5, Start, Start.AddMinutes(minutesAfterStart)));

        Assert.Equal("booking.attendance_mode_change_after_start", ex.Message);
        Assert.Equal(AttendanceMode.InPerson, booking.AttendanceMode);
    }

    [Theory]
    [InlineData(ClassFormat.InPerson)]
    [InlineData(ClassFormat.Online)]
    public void ChangeAttendanceMode_OnAClassThatIsNotHybrid_IsRefused(ClassFormat format)
    {
        var booking = Book(format);
        booking.Confirm(5, false, Now, format);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            booking.ChangeAttendanceMode(AttendanceMode.Online, format, 5, Start, Now));

        Assert.Equal("booking.attendance_mode_fixed", ex.Message);
    }

    [Fact]
    public void ChangeAttendanceMode_ToTheSameMode_RaisesNothing()
    {
        var booking = ConfirmedHybrid(AttendanceMode.Online);

        booking.ChangeAttendanceMode(AttendanceMode.Online, ClassFormat.Hybrid, 0, Start, Now);

        Assert.Empty(booking.DomainEvents);
    }

    [Fact]
    public void ChangeAttendanceMode_OnACancelledBooking_IsRefused()
    {
        var booking = ConfirmedHybrid(AttendanceMode.InPerson);
        booking.Cancel(Now, Start, TimeSpan.Zero, "client_cancelled");

        var ex = Assert.Throws<InvalidOperationException>(() =>
            booking.ChangeAttendanceMode(AttendanceMode.Online, ClassFormat.Hybrid, 5, Start, Now));

        Assert.Equal("booking.invalid_transition", ex.Message);
    }
}

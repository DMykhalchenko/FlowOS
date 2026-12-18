// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// #13155 (D52-X104) — «Мало записів» is one of three: nothing (the default), the reminder or the cancel rule, never two.
public sealed class LowAttendanceRuleTests
{
    private static readonly DateTimeOffset Start = new(2030, 1, 10, 18, 0, 0, TimeSpan.Zero);

    private static ScheduleSlot ASlot(int capacity = 10) =>
        ScheduleSlot.Create(TenantId.New(), "Morning Yoga", new TimeRange(Start, Start.AddHours(1)), capacity, "Hatha", HallId.New());

    [Fact]
    public void ANewSlot_HasNothing()
    {
        var slot = ASlot();

        Assert.Null(slot.RemindBelowCount);
        Assert.Null(slot.MinBookings);
    }

    [Fact]
    public void TheReminder_IsKept_AndCancelsNothing()
    {
        var slot = ASlot();

        slot.ApplyLowAttendanceRule(null, 3);

        Assert.Equal(3, slot.RemindBelowCount);
        Assert.Null(slot.MinBookings);
        Assert.False(slot.IsMinBookingsCheckDue(Start.AddHours(-1)));
    }

    [Fact]
    public void TheCancelRule_ReplacesTheReminder()
    {
        var slot = ASlot();
        slot.ApplyLowAttendanceRule(null, 3);

        slot.ApplyLowAttendanceRule(new MinBookingsRule(4, 6), null);

        Assert.Null(slot.RemindBelowCount);
        Assert.Equal(new MinBookingsRule(4, 6), slot.MinBookings);
    }

    [Fact]
    public void TheReminder_ReplacesTheCancelRule_AndTheCheckIsNoLongerDue()
    {
        var slot = ASlot();
        slot.OpenBooking();
        slot.ApplyLowAttendanceRule(new MinBookingsRule(4, 6), null);

        slot.ApplyLowAttendanceRule(null, 2);

        Assert.Null(slot.MinBookings);
        Assert.Equal(2, slot.RemindBelowCount);
        Assert.False(slot.IsMinBookingsCheckDue(Start.AddHours(-5)));
    }

    [Fact]
    public void Nothing_ClearsBoth()
    {
        var slot = ASlot();
        slot.ApplyLowAttendanceRule(null, 3);

        slot.ApplyLowAttendanceRule(null, null);

        Assert.Null(slot.RemindBelowCount);
        Assert.Null(slot.MinBookings);
    }

    [Fact]
    public void BothAtOnce_IsRefused_AndNeitherIsKept()
    {
        var slot = ASlot();

        var refusal = Assert.Throws<InvalidOperationException>(() => slot.ApplyLowAttendanceRule(new MinBookingsRule(3, 3), 3));

        Assert.Equal("schedule.min_bookings_invalid", refusal.Message);
        Assert.Null(slot.RemindBelowCount);
        Assert.Null(slot.MinBookings);
    }

    [Theory]
    [InlineData(0, "schedule.min_bookings_invalid")]
    [InlineData(11, "schedule.min_bookings_exceeds_capacity")]
    public void TheReminderMinimum_IsOneToTheSeats(int minimum, string code)
    {
        var slot = ASlot(capacity: 10);

        var refusal = Assert.Throws<InvalidOperationException>(() => slot.ApplyLowAttendanceRule(null, minimum));

        Assert.Equal(code, refusal.Message);
        Assert.Null(slot.RemindBelowCount);
    }

    [Fact]
    public void AnExistingCancelRule_StaysTheCancelRule_NothingIsRemindedForIt()
    {
        var slot = ASlot();
        slot.SetMinBookingsRule(new MinBookingsRule(3, 3));

        Assert.Equal(new MinBookingsRule(3, 3), slot.MinBookings);
        Assert.Null(slot.RemindBelowCount);
    }

    [Fact]
    public void ASmallerClass_MustStillReachTheReminderMinimum()
    {
        var slot = ASlot(capacity: 10);
        slot.ApplyLowAttendanceRule(null, 8);

        var refusal = Assert.Throws<InvalidOperationException>(() => slot.UpdateDetails(slot.Title, "Hatha", slot.HallId, 5, slot.PriceKopecks, hallCapacity: null, slot.Description, location: null));

        Assert.Equal("schedule.min_bookings_exceeds_capacity", refusal.Message);
    }
}

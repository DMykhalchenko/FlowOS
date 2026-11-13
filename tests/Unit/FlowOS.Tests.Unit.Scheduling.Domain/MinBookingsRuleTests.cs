// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// D52-B1 (#10300) — «Скасувати, якщо мало записів»: N is 1…capacity, the time is one of 1/2/3/6/12/24 h, the rule is off by default and
// is not locked by bookings.
public sealed class MinBookingsRuleTests
{
    private static readonly DateTimeOffset Start = new(2030, 1, 10, 18, 0, 0, TimeSpan.Zero);

    private static ScheduleSlot ASlot(int capacity = 10) =>
        ScheduleSlot.Create(TenantId.New(), "Morning Yoga", new TimeRange(Start, Start.AddHours(1)), capacity, "Hatha", HallId.New());

    [Fact]
    public void ANewSlot_HasNoRule()
    {
        var slot = ASlot();

        Assert.Null(slot.MinBookings);
        Assert.Null(slot.MinBookingsCount);
        Assert.Null(slot.MinBookingsHoursBefore);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(12)]
    [InlineData(24)]
    public void TheChosenHours_AreAccepted(int hours)
    {
        var slot = ASlot();

        slot.SetMinBookingsRule(MinBookingsRule.Create(2, hours, slot.Capacity));

        Assert.Equal(new MinBookingsRule(2, hours), slot.MinBookings);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(48)]
    public void AnHourOutsideTheList_IsRefused(int hours)
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => MinBookingsRule.Create(2, hours, 10));

        Assert.Equal("schedule.min_bookings_hours_invalid", refusal.Message);
    }

    [Fact]
    public void NoBooking_IsOne_AndZeroIsRefused()
    {
        Assert.Equal(1, MinBookingsRule.Create(1, MinBookingsRule.DefaultHoursBefore, 10).MinBookings);

        var refusal = Assert.Throws<InvalidOperationException>(() => MinBookingsRule.Create(0, 3, 10));
        Assert.Equal("schedule.min_bookings_invalid", refusal.Message);
    }

    [Fact]
    public void AMinimum_AboveCapacity_IsRefused()
    {
        Assert.Equal(10, MinBookingsRule.Create(10, 3, 10).MinBookings);

        var refusal = Assert.Throws<InvalidOperationException>(() => MinBookingsRule.Create(11, 3, 10));
        Assert.Equal("schedule.min_bookings_exceeds_capacity", refusal.Message);
    }

    [Fact]
    public void TheRule_CanBeSwitchedOff()
    {
        var slot = ASlot();
        slot.SetMinBookingsRule(new MinBookingsRule(3, 6));

        slot.SetMinBookingsRule(null);

        Assert.Null(slot.MinBookings);
    }

    [Fact]
    public void TheDefaultHours_IsThree_AndIsOneOfTheList()
    {
        Assert.Equal(3, MinBookingsRule.DefaultHoursBefore);
        Assert.Contains(MinBookingsRule.DefaultHoursBefore, MinBookingsRule.AllowedHours);
    }

    [Fact]
    public void Setting_TheSameRule_IsSilent()
    {
        var slot = ASlot();
        slot.SetMinBookingsRule(new MinBookingsRule(3, 6));
        var sequence = slot.Sequence;

        slot.SetMinBookingsRule(new MinBookingsRule(3, 6));

        Assert.Equal(sequence, slot.Sequence);
    }

    [Fact]
    public void CheckAt_IsTheChosenHoursBeforeTheStart()
    {
        var start = new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);

        Assert.Equal(start.AddHours(-6), new MinBookingsRule(2, 6).CheckAtUtc(start));
    }

    [Fact]
    public void ACancelledClass_TakesNoRule()
    {
        var slot = ASlot();
        slot.Cancel("host", Start.AddDays(-5));

        var refusal = Assert.Throws<InvalidOperationException>(() => slot.SetMinBookingsRule(new MinBookingsRule(2, 3)));

        Assert.NotEmpty(refusal.Message);
    }

    [Fact]
    public void ShrinkingTheClass_BelowTheMinimum_IsRefused()
    {
        var slot = ASlot(10);
        slot.SetMinBookingsRule(new MinBookingsRule(8, 3));

        var refusal = Assert.Throws<InvalidOperationException>(() =>
            slot.UpdateDetails(slot.Title, "Hatha", slot.HallId, 5, slot.PriceKopecks, hallCapacity: null, slot.Description, location: null));

        Assert.Equal("schedule.min_bookings_exceeds_capacity", refusal.Message);
    }

    private static ScheduleSlot AnOpenSlot(MinBookingsRule rule, int capacity = 10)
    {
        var slot = ASlot(capacity);
        slot.SetMinBookingsRule(rule);
        slot.OpenBooking(nowUtc: Start.AddDays(-10));
        return slot;
    }

    [Fact]
    public void BeforeItsMoment_TheCheckIsNotDue()
    {
        var slot = AnOpenSlot(new MinBookingsRule(3, 6));

        Assert.False(slot.IsMinBookingsCheckDue(Start.AddHours(-6).AddSeconds(-1)));
        Assert.True(slot.IsMinBookingsCheckDue(Start.AddHours(-6)));
    }

    [Fact]
    public void AClassThatHasBegun_IsNotChecked()
    {
        var slot = AnOpenSlot(new MinBookingsRule(3, 6));

        Assert.False(slot.IsMinBookingsCheckDue(Start));
    }

    [Fact]
    public void FewerThanTheMinimum_CancelsTheClass_AndSaysHowManyOfHowMany()
    {
        var slot = AnOpenSlot(new MinBookingsRule(3, 6));
        slot.ClearDomainEvents();

        var cancelled = slot.CompleteMinBookingsCheck(2, Start.AddHours(-6));

        Assert.True(cancelled);
        Assert.Equal(ScheduleSlotStatus.Cancelled, slot.Status);
        var @event = Assert.Single(slot.DomainEvents.OfType<ClassCancelled>());
        Assert.Equal(ScheduleSlot.MinBookingsCancelReason, @event.ReasonCode);
        Assert.Equal(2, @event.BookedCount);
        Assert.Equal(3, @event.MinBookings);
        Assert.True(@event.WasBookingOpen);
    }

    [Fact]
    public void AtTheMinimum_TheClassGoesOn_AndIsNotCheckedAgain()
    {
        var slot = AnOpenSlot(new MinBookingsRule(3, 6));

        var cancelled = slot.CompleteMinBookingsCheck(3, Start.AddHours(-6));

        Assert.False(cancelled);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
        Assert.False(slot.IsMinBookingsCheckDue(Start.AddHours(-5)));
    }

    [Fact]
    public void CompletingTheCheck_WhenNotDue_IsRefused()
    {
        var slot = AnOpenSlot(new MinBookingsRule(3, 6));

        var refusal = Assert.Throws<InvalidOperationException>(() => slot.CompleteMinBookingsCheck(0, Start.AddHours(-7)));

        Assert.Equal("schedule.min_bookings_check_not_due", refusal.Message);
    }

    [Fact]
    public void ABookingOpenedAfterItsMoment_IsNeverChecked()
    {
        var slot = ASlot();
        slot.SetMinBookingsRule(new MinBookingsRule(3, 6));

        slot.OpenBooking(nowUtc: Start.AddHours(-2));

        Assert.False(slot.IsMinBookingsCheckDue(Start.AddHours(-1)));
    }

    [Fact]
    public void ARuleSetAfterItsMoment_IsNeverChecked()
    {
        var slot = ASlot();
        slot.OpenBooking(nowUtc: Start.AddDays(-10));

        slot.SetMinBookingsRule(new MinBookingsRule(3, 6), Start.AddHours(-2));

        Assert.False(slot.IsMinBookingsCheckDue(Start.AddHours(-1)));
    }

    [Fact]
    public void ChangingTheRule_BeforeItsMoment_GivesItsOwnCheck()
    {
        var slot = AnOpenSlot(new MinBookingsRule(3, 6));

        slot.SetMinBookingsRule(new MinBookingsRule(2, 3), Start.AddDays(-1));

        Assert.False(slot.IsMinBookingsCheckDue(Start.AddHours(-4)));
        Assert.True(slot.IsMinBookingsCheckDue(Start.AddHours(-3)));
    }

    [Fact]
    public void APausedClass_IsNotDue()
    {
        var slot = AnOpenSlot(new MinBookingsRule(3, 6));
        slot.Pause(Start.AddDays(-1), Start.AddDays(-5));

        Assert.False(slot.IsMinBookingsCheckDue(Start.AddHours(-6)));
    }
}

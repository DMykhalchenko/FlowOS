// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// #12066 — opening is the way out of a draft only. Each refused state is entered through its real transition and must still be in it, with its own
// stamp, after the refusal; the draft case beside them opens, so an OpenBooking that refused everything would not pass.
public sealed class ScheduleSlotOpenBookingTests
{
    private static readonly HallId Space = HallId.New();
    private static readonly DateTimeOffset Now = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);

    private static ScheduleSlot OpenClass()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Yoga", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 8, "Hatha", Space);
        slot.OpenBooking(nowUtc: Now);
        slot.ClearDomainEvents();
        return slot;
    }

    [Fact]
    public void ADraft_Opens_AndAnnouncesIt()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Yoga", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 8, "Hatha", Space);

        slot.OpenBooking(nowUtc: Now);

        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
        Assert.Contains(slot.DomainEvents, e => e is BookingOpened);
    }

    [Fact]
    public void AnOpenClass_OpenedAgain_ChangesNothing_AndAnnouncesNothing()
    {
        var slot = OpenClass();
        var openedAt = slot.BookingOpenedAtUtc;

        slot.OpenBooking(nowUtc: Now.AddMinutes(5));

        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
        Assert.Equal(openedAt, slot.BookingOpenedAtUtc);
        Assert.Empty(slot.DomainEvents);
    }

    [Fact]
    public void APausedClass_IsRefused_AndStaysPausedUntilItResumes()
    {
        var slot = OpenClass();
        slot.Pause(Now.AddMinutes(30), Now);
        slot.ClearDomainEvents();

        var ex = Assert.Throws<InvalidOperationException>(() => slot.OpenBooking(nowUtc: Now));

        Assert.Equal("schedule.slot_not_openable", ex.Message);
        Assert.Equal(ScheduleSlotStatus.Paused, slot.Status);
        Assert.Equal(Now.AddMinutes(30), slot.ResumeAtUtc);
        Assert.Empty(slot.DomainEvents);
    }

    [Fact]
    public void AClassInAlarm_IsRefused_AndKeepsItsAlarm()
    {
        var slot = OpenClass();
        slot.EnterAlarm(Now);
        slot.ClearDomainEvents();

        var ex = Assert.Throws<InvalidOperationException>(() => slot.OpenBooking(nowUtc: Now));

        Assert.Equal("schedule.slot_not_openable", ex.Message);
        Assert.Equal(ScheduleSlotStatus.Alarm, slot.Status);
        Assert.Equal(Now, slot.AlarmSinceUtc);
        Assert.Empty(slot.DomainEvents);
    }

    [Fact]
    public void AMovedClass_IsRefused_AndWaitsForItsNewTime()
    {
        var slot = OpenClass();
        slot.EnterAlarm(Now);
        slot.MoveFromAlarm(Now.AddHours(3));
        slot.ClearDomainEvents();

        var ex = Assert.Throws<InvalidOperationException>(() => slot.OpenBooking(nowUtc: Now.AddHours(3)));

        Assert.Equal("schedule.slot_not_openable", ex.Message);
        Assert.Equal(ScheduleSlotStatus.MovedPending, slot.Status);
        Assert.Empty(slot.DomainEvents);
    }
}

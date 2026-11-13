using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// #10148 (owner 11.11) — the moment a class was PUBLISHED is a fact of its own: written once when it is first opened for booking, never again, never backfilled.
public sealed class ScheduleSlotBookingOpenedAtTests
{
    private static readonly HallId Space = HallId.New();
    private static readonly DateTimeOffset Now = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);

    private static ScheduleSlot NewClass() =>
        ScheduleSlot.Create(TenantId.New(), "Yoga", new TimeRange(Now.AddDays(3), Now.AddDays(3).AddHours(1)), 8, "Hatha", Space);

    [Fact]
    public void ANewClassHasNoBookingOpenedMoment_UntilItIsOpened()
    {
        Assert.Null(NewClass().BookingOpenedAtUtc);
    }

    [Fact]
    public void OpenBooking_RecordsTheMomentTheClassWasPublished()
    {
        var slot = NewClass();

        slot.OpenBooking(nowUtc: Now);

        Assert.Equal(Now, slot.BookingOpenedAtUtc);
    }

    [Fact]
    public void OpenBooking_AgainLaterDoesNotMoveTheMoment()
    {
        var slot = NewClass();
        slot.OpenBooking(nowUtc: Now);

        slot.OpenBooking(nowUtc: Now.AddHours(5));

        Assert.Equal(Now, slot.BookingOpenedAtUtc);
    }

    [Fact]
    public void AnEditPauseAndResume_DoNotTouchTheMoment_UpdatedAtIsNotIt()
    {
        var slot = NewClass();
        slot.OpenBooking(nowUtc: Now);

        slot.Pause(Now.AddHours(30), Now.AddHours(1));
        slot.Resume(Now.AddHours(2));

        Assert.Equal(Now, slot.BookingOpenedAtUtc);
        Assert.NotEqual(slot.BookingOpenedAtUtc, slot.UpdatedAt);
    }
}

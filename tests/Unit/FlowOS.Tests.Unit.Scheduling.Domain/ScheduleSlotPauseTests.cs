using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// #7309 / DEC-182 item 3, DEC-192 F2 — a class paused by hand, with the time it goes on and no reason.
public sealed class ScheduleSlotPauseTests
{
    private static readonly HallId Space = HallId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    // An open class that starts in an hour and ends in two; Pause needs only that it has not ended.
    private static ScheduleSlot OpenClass()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Yoga", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 8, "Hatha", Space);
        slot.OpenBooking();
        slot.ClearDomainEvents();
        return slot;
    }

    [Fact]
    public void Pause_AnOpenClass_RecordsTheResumeTimeAndRaisesClassPaused()
    {
        var slot = OpenClass();
        var resumeAt = Now.AddMinutes(30);

        slot.Pause(resumeAt, Now);

        Assert.Equal(ScheduleSlotStatus.Paused, slot.Status);
        Assert.Equal(resumeAt, slot.ResumeAtUtc);
        var paused = Assert.IsType<ClassPaused>(Assert.Single(slot.DomainEvents));
        Assert.Equal(resumeAt, paused.ResumeAtUtc);
        Assert.Equal(slot.TenantId, paused.TenantId);
    }

    [Fact]
    public void Pause_MakesTheClassUnbookable()
    {
        var slot = OpenClass();

        slot.Pause(Now.AddMinutes(30), Now);

        Assert.False(slot.IsBookableAt(Now.AddMinutes(-10)));
    }

    [Fact]
    public void Pause_ADraft_IsRefused()
    {
        var draft = ScheduleSlot.CreateDraft(TenantId.New(), "Чернетка");

        var ex = Assert.Throws<InvalidOperationException>(() => draft.Pause(Now.AddMinutes(30), Now));

        Assert.Equal("schedule.slot_not_open_for_pause", ex.Message);
    }

    [Fact]
    public void Pause_ACancelledClass_IsRefused()
    {
        var slot = OpenClass();
        slot.Cancel("host_ill", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.Pause(Now.AddMinutes(30), Now));

        Assert.Equal("schedule.class_cancelled", ex.Message);
    }

    [Fact]
    public void Pause_ResumeTimeNotInTheFuture_IsRefused()
    {
        var slot = OpenClass();

        var ex = Assert.Throws<InvalidOperationException>(() => slot.Pause(Now, Now));

        Assert.Equal("schedule.resume_time_in_past", ex.Message);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    [Fact]
    public void Pause_AClassThatHasEnded_IsRefused()
    {
        var slot = OpenClass();

        var ex = Assert.Throws<InvalidOperationException>(() => slot.Pause(Now.AddDays(1), Now.AddHours(3)));

        Assert.Equal("schedule.slot_already_ended", ex.Message);
    }

    [Fact]
    public void Pause_AlreadyPaused_IsRefused()
    {
        var slot = OpenClass();
        slot.Pause(Now.AddMinutes(30), Now);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.Pause(Now.AddMinutes(45), Now));

        Assert.Equal("schedule.slot_already_paused", ex.Message);
    }

    [Fact]
    public void Resume_PutsTheClassBackAndClearsTheTime()
    {
        var slot = OpenClass();
        slot.Pause(Now.AddMinutes(30), Now);
        slot.ClearDomainEvents();

        slot.Resume(Now.AddMinutes(5));

        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
        Assert.Null(slot.ResumeAtUtc);
        Assert.IsType<ClassResumed>(Assert.Single(slot.DomainEvents));
    }

    [Fact]
    public void Resume_AClassThatIsNotPaused_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => OpenClass().Resume(Now));

        Assert.Equal("schedule.slot_not_paused", ex.Message);
    }

    [Fact]
    public void Cancel_APausedClassBeforeItStarts_StillCountsAsWasBookingOpenAndClearsTheTime()
    {
        var slot = OpenClass();
        slot.Pause(Now.AddMinutes(30), Now);
        slot.ClearDomainEvents();

        slot.Cancel("host_ill", Now);

        Assert.Null(slot.ResumeAtUtc);
        Assert.True(Assert.IsType<ClassCancelled>(Assert.Single(slot.DomainEvents)).WasBookingOpen);
    }
}

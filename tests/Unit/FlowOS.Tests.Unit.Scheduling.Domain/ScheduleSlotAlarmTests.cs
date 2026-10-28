using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// #7347 / DEC-229 item 5 — an alarm is a state of its own, not a pause.
public sealed class ScheduleSlotAlarmTests
{
    private static readonly HallId Space = HallId.New();
    private static readonly DateTimeOffset Now = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);

    private static ScheduleSlot OpenClass()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Yoga", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 8, "Hatha", Space);
        slot.OpenBooking();
        slot.ClearDomainEvents();
        return slot;
    }

    [Fact]
    public void TheAlarmStatus_IsWrittenOutAsFour_AfterPaused()
    {
        Assert.Equal(3, (int)ScheduleSlotStatus.Paused);
        Assert.Equal(4, (int)ScheduleSlotStatus.Alarm);
    }

    [Fact]
    public void EnterAlarm_AnOpenClass_HoldsItAndRaisesClassAlarmEntered()
    {
        var slot = OpenClass();

        slot.EnterAlarm(Now);

        Assert.Equal(ScheduleSlotStatus.Alarm, slot.Status);
        Assert.Equal(Now, slot.AlarmSinceUtc);
        var entered = Assert.IsType<ClassAlarmEntered>(Assert.Single(slot.DomainEvents));
        Assert.Equal(Now, entered.EnteredAtUtc);
        Assert.Equal(slot.TenantId, entered.TenantId);
    }

    [Fact]
    public void EnterAlarm_MakesTheClassUnbookable_ButKeepsItsHall()
    {
        var slot = OpenClass();

        slot.EnterAlarm(Now);

        Assert.False(slot.IsBookableAt(Now.AddMinutes(-10)));
        Assert.Equal(Space, slot.HallId);
    }

    [Fact]
    public void EnterAlarm_ARunningClass_IsAllowed()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Yoga", new TimeRange(Now.AddMinutes(10), Now.AddHours(1)), 8, "Hatha", Space);
        slot.OpenBooking();

        slot.EnterAlarm(Now.AddMinutes(30));

        Assert.Equal(ScheduleSlotStatus.Alarm, slot.Status);
    }

    [Fact]
    public void EnterAlarm_WhileInAlarm_IsANoOp_AndRaisesNothingNew()
    {
        var slot = OpenClass();
        slot.EnterAlarm(Now);
        slot.ClearDomainEvents();

        slot.EnterAlarm(Now.AddMinutes(5));

        Assert.Equal(Now, slot.AlarmSinceUtc);
        Assert.Empty(slot.DomainEvents);
    }

    [Fact]
    public void EnterAlarm_ADraft_IsRefused()
    {
        var draft = ScheduleSlot.CreateDraft(TenantId.New(), "Чернетка");

        var ex = Assert.Throws<InvalidOperationException>(() => draft.EnterAlarm(Now));

        Assert.Equal("schedule.slot_not_open_for_alarm", ex.Message);
    }

    [Fact]
    public void EnterAlarm_APausedClass_OverridesThePause_AndKeepsItsResumeTime()
    {
        var slot = OpenClass();
        var resumeAt = Now.AddMinutes(30);
        slot.Pause(resumeAt, Now);
        slot.ClearDomainEvents();

        slot.EnterAlarm(Now.AddMinutes(1));

        Assert.Equal(ScheduleSlotStatus.Alarm, slot.Status);
        Assert.Equal(resumeAt, slot.ResumeAtUtc);
        Assert.IsType<ClassAlarmEntered>(Assert.Single(slot.DomainEvents));
    }

    [Fact]
    public void EndAlarm_OverAPause_GivesThePauseBack_WithTheSameResumeTime()
    {
        var slot = OpenClass();
        var resumeAt = Now.AddMinutes(30);
        slot.Pause(resumeAt, Now);
        slot.EnterAlarm(Now.AddMinutes(1));

        slot.EndAlarm(Now.AddMinutes(10));

        Assert.Equal(ScheduleSlotStatus.Paused, slot.Status);
        Assert.Equal(resumeAt, slot.ResumeAtUtc);
        Assert.Null(slot.AlarmSinceUtc);
    }

    [Fact]
    public void Resume_AClassInAnAlarmOverAPause_IsRefused_TheAlarmMustEndFirst()
    {
        var slot = OpenClass();
        slot.Pause(Now.AddMinutes(30), Now);
        slot.EnterAlarm(Now.AddMinutes(1));

        Assert.Equal("schedule.slot_not_paused", Assert.Throws<InvalidOperationException>(() => slot.Resume(Now.AddMinutes(2))).Message);
    }

    [Fact]
    public void EnterAlarm_ACancelledClass_IsRefused()
    {
        var slot = OpenClass();
        slot.Cancel("host", Now);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.EnterAlarm(Now));

        Assert.Equal("schedule.class_cancelled", ex.Message);
    }

    [Fact]
    public void EnterAlarm_AClassThatHasEnded_IsRefused()
    {
        var slot = OpenClass();

        var ex = Assert.Throws<InvalidOperationException>(() => slot.EnterAlarm(Now.AddHours(3)));

        Assert.Equal("schedule.slot_already_ended", ex.Message);
    }

    [Fact]
    public void EndAlarm_OpensTheClassAgain_AndSaysWhenTheAlarmBegan()
    {
        var slot = OpenClass();
        slot.EnterAlarm(Now);
        slot.ClearDomainEvents();

        slot.EndAlarm(Now.AddMinutes(20));

        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
        Assert.Null(slot.AlarmSinceUtc);
        var ended = Assert.IsType<ClassAlarmEnded>(Assert.Single(slot.DomainEvents));
        Assert.Equal(Now, ended.EnteredAtUtc);
        Assert.Equal(Now.AddMinutes(20), ended.EndedAtUtc);
    }

    [Fact]
    public void EndAlarm_ANotAlarmedClass_IsRefused()
    {
        var slot = OpenClass();

        var ex = Assert.Throws<InvalidOperationException>(() => slot.EndAlarm(Now));

        Assert.Equal("schedule.slot_not_in_alarm", ex.Message);
    }

    [Fact]
    public void PauseAndResume_AnAlarmedClass_AreRefused()
    {
        var slot = OpenClass();
        slot.EnterAlarm(Now);

        Assert.Equal("schedule.slot_not_open_for_pause", Assert.Throws<InvalidOperationException>(() => slot.Pause(Now.AddMinutes(30), Now)).Message);
        Assert.Equal("schedule.slot_not_paused", Assert.Throws<InvalidOperationException>(() => slot.Resume(Now)).Message);
    }

    [Fact]
    public void Cancel_BeforeTheStart_FromAlarm_ClearsTheAlarm_EndsItOnTheEventStream_AndTellsTheClassWasOpen()
    {
        var slot = OpenClass();
        slot.EnterAlarm(Now);
        slot.ClearDomainEvents();

        slot.Cancel("host", Now.AddMinutes(5));

        Assert.Equal(ScheduleSlotStatus.Cancelled, slot.Status);
        Assert.Null(slot.AlarmSinceUtc);
        Assert.True(slot.DomainEvents.OfType<ClassCancelled>().Single().WasBookingOpen);
        var ended = slot.DomainEvents.OfType<ClassAlarmEnded>().Single();
        Assert.Equal(Now, ended.EnteredAtUtc);
        Assert.Equal(Now.AddMinutes(5), ended.EndedAtUtc);
    }

    [Fact]
    public void Cancel_OfAClassNotInAlarm_RaisesNoAlarmEnded()
    {
        var slot = OpenClass();

        slot.Cancel("host", Now);

        Assert.Empty(slot.DomainEvents.OfType<ClassAlarmEnded>());
    }
}

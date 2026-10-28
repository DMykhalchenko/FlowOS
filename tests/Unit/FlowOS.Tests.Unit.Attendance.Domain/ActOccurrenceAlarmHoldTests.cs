using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// #7347 / DEC-229 item 6 — an alarm holds a class; the time it holds it is not the host's closing time.
public sealed class ActOccurrenceAlarmHoldTests
{
    private static readonly DateTimeOffset End = new(2099, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static ActOccurrence Open() =>
        ActOccurrence.Open(TenantId.New(), SlotId.New(), TrustSubjectRef.From(PlatformActorId.New()), End);

    [Fact]
    public void HoldForAlarm_RecordsWhenTheHoldBegan_AndCountsNothingYet()
    {
        var occurrence = Open();

        occurrence.HoldForAlarm(End.AddMinutes(-30));

        Assert.Equal(End.AddMinutes(-30), occurrence.AlarmHeldSinceUtc);
        Assert.Equal(TimeSpan.Zero, occurrence.AlarmHeldTotal);
    }

    [Fact]
    public void HoldForAlarm_Twice_KeepsTheFirstMoment()
    {
        var occurrence = Open();
        occurrence.HoldForAlarm(End.AddMinutes(-30));

        occurrence.HoldForAlarm(End.AddMinutes(-10));

        Assert.Equal(End.AddMinutes(-30), occurrence.AlarmHeldSinceUtc);
    }

    [Fact]
    public void ReleaseFromAlarm_CountsOnlyTheTimeAfterTheClassEnded_AndClearsTheHold()
    {
        var occurrence = Open();
        occurrence.HoldForAlarm(End.AddMinutes(-30));

        occurrence.ReleaseFromAlarm(End.AddMinutes(60));

        Assert.Null(occurrence.AlarmHeldSinceUtc);
        Assert.Equal(TimeSpan.FromMinutes(60), occurrence.AlarmHeldTotal);
    }

    [Fact]
    public void AnAlarmThatEndedBeforeTheClassDid_TookNoneOfTheClosingTime()
    {
        var occurrence = Open();
        occurrence.HoldForAlarm(End.AddMinutes(-50));

        occurrence.ReleaseFromAlarm(End.AddMinutes(-10));

        Assert.Equal(TimeSpan.Zero, occurrence.AlarmHeldTotal);
        Assert.Null(occurrence.AlarmHeldSinceUtc);
    }

    // Outbox delivery is at-least-once and each handler retries on its own: «ended» can be handled before «entered». A hold that is not newer than the
    // release that was already seen belongs to that alarm, over; if it stuck, the occurrence would never time out and would block the reflection inbox.
    [Fact]
    public void AHoldArrivingAfterItsOwnRelease_DoesNotStick()
    {
        var occurrence = Open();

        occurrence.ReleaseFromAlarm(End.AddMinutes(40));
        occurrence.HoldForAlarm(End.AddMinutes(-20));

        Assert.Null(occurrence.AlarmHeldSinceUtc);
        Assert.Equal(TimeSpan.Zero, occurrence.AlarmHeldTotal);
    }

    [Fact]
    public void AHoldForALaterAlarm_IsNotMistakenForTheOneThatEnded()
    {
        var occurrence = Open();
        occurrence.ReleaseFromAlarm(End.AddMinutes(40));

        occurrence.HoldForAlarm(End.AddMinutes(90));

        Assert.Equal(End.AddMinutes(90), occurrence.AlarmHeldSinceUtc);
    }

    [Fact]
    public void ReleaseFromAlarm_Twice_CountsTheHeldTimeOnce()
    {
        var occurrence = Open();
        occurrence.HoldForAlarm(End);
        occurrence.ReleaseFromAlarm(End.AddMinutes(45));

        occurrence.ReleaseFromAlarm(End.AddMinutes(200));

        Assert.Equal(TimeSpan.FromMinutes(45), occurrence.AlarmHeldTotal);
    }

    [Fact]
    public void TwoAlarms_AddUp()
    {
        var occurrence = Open();
        occurrence.HoldForAlarm(End);
        occurrence.ReleaseFromAlarm(End.AddMinutes(20));
        occurrence.HoldForAlarm(End.AddMinutes(100));
        occurrence.ReleaseFromAlarm(End.AddMinutes(130));

        Assert.Equal(TimeSpan.FromMinutes(50), occurrence.AlarmHeldTotal);
    }

    [Fact]
    public void ReleaseFromAlarm_WithNothingHeld_ChangesNothing()
    {
        var occurrence = Open();

        occurrence.ReleaseFromAlarm(End.AddMinutes(10));

        Assert.Equal(TimeSpan.Zero, occurrence.AlarmHeldTotal);
        Assert.Null(occurrence.AlarmHeldSinceUtc);
    }

    [Fact]
    public void ReleaseFromAlarm_AMomentBeforeTheHold_NeverTakesTimeAway()
    {
        var occurrence = Open();
        occurrence.HoldForAlarm(End);

        occurrence.ReleaseFromAlarm(End.AddMinutes(-5));

        Assert.Equal(TimeSpan.Zero, occurrence.AlarmHeldTotal);
        Assert.Null(occurrence.AlarmHeldSinceUtc);
    }

    [Fact]
    public void HoldForAlarm_AnAbandonedRecord_IsLeftAlone()
    {
        var occurrence = Open();
        occurrence.Abandon("test", End);

        occurrence.HoldForAlarm(End);

        Assert.Null(occurrence.AlarmHeldSinceUtc);
    }

    [Fact]
    public void MarkMoved_ClosesTheActWithItsOwnOutcome_DropsTheHold_AndRaisesOneEvent()
    {
        var occurrence = Open();
        occurrence.HoldForAlarm(End.AddMinutes(-30));

        occurrence.MarkMoved(End.AddHours(1));

        Assert.Equal(OccurrenceStatus.Moved, occurrence.Status);
        Assert.Null(occurrence.AlarmHeldSinceUtc);
        Assert.Single(occurrence.DomainEvents.OfType<FlowOS.Modules.Attendance.Domain.Events.OccurrenceMoved>());
        Assert.DoesNotContain(occurrence.DomainEvents, e => e is FlowOS.Modules.Attendance.Domain.Events.OccurrenceSealed or FlowOS.Modules.Attendance.Domain.Events.OccurrenceAbandoned);
    }

    [Fact]
    public void MarkMoved_Twice_RaisesOnce_AndAnAbandonedActIsLeftAlone()
    {
        var occurrence = Open();
        occurrence.MarkMoved(End);
        occurrence.MarkMoved(End.AddMinutes(5));
        Assert.Single(occurrence.DomainEvents.OfType<FlowOS.Modules.Attendance.Domain.Events.OccurrenceMoved>());

        var abandoned = Open();
        abandoned.Abandon("class_cancelled", End);
        abandoned.MarkMoved(End);
        Assert.Equal(OccurrenceStatus.Abandoned, abandoned.Status);
    }

    [Fact]
    public void AMovedAct_RefusesFurtherRosterEdits_AndTheValueIsAppendedAsFour()
    {
        var occurrence = Open();
        occurrence.MarkMoved(End);

        Assert.Equal("act.occurrence_moved", Assert.Throws<InvalidOperationException>(() => occurrence.AdvanceToClosing(End.AddHours(1))).Message);
        Assert.Equal(4, (int)OccurrenceStatus.Moved);
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// DEC-255 D21-S1 / #10431 — the leader of a class that has not begun tells the space she cannot come; she stays the leader until the host replaces her.
public sealed class ScheduleSlotReportLeaderCannotComeTests
{
    private static readonly DateTimeOffset Start = new(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = Start.AddDays(-3);
    private static readonly TimeRange Range = new(Start, Start.AddMinutes(90));

    private static ScheduleSlot OpenSlot(StudioInstructorId? leader, IReadOnlyList<SlotPart>? parts = null)
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Практика", Range, 10, "yoga", HallId.New(), leader, parts: parts);
        slot.OpenBooking();
        slot.ClearDomainEvents();
        return slot;
    }

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Fact]
    public void TheLeader_IsRecorded_RaisesTheEvent_AndStaysTheLeader()
    {
        var maria = StudioInstructorId.New();
        var slot = OpenSlot(maria);

        slot.ReportLeaderCannotCome(maria, Now);

        Assert.Equal(Now, slot.LeaderCannotComeAtUtc);
        Assert.Equal(maria, slot.InstructorId);
        var raised = Assert.Single(slot.DomainEvents.OfType<SlotLeaderCannotCome>());
        Assert.Equal((slot.Id, maria, Now), (raised.SlotId, raised.LeaderId, raised.OccurredAtUtc));
    }

    [Fact]
    public void ASecondReport_ChangesNothing_AndRaisesNothing()
    {
        var maria = StudioInstructorId.New();
        var slot = OpenSlot(maria);
        slot.ReportLeaderCannotCome(maria, Now);
        slot.ClearDomainEvents();

        slot.ReportLeaderCannotCome(maria, Now.AddHours(1));

        Assert.Equal(Now, slot.LeaderCannotComeAtUtc);
        Assert.Empty(slot.DomainEvents);
    }

    [Fact]
    public void AnyoneButTheLeader_IsRefused()
    {
        var slot = OpenSlot(StudioInstructorId.New());

        Assert.Equal("schedule.not_the_leader", KeyOf(() => slot.ReportLeaderCannotCome(StudioInstructorId.New(), Now)));
        Assert.Null(slot.LeaderCannotComeAtUtc);
        Assert.Empty(slot.DomainEvents);
    }

    [Fact]
    public void TheLeaderOfOnePartOfAClass_MayReport()
    {
        var first = StudioInstructorId.New();
        var second = StudioInstructorId.New();
        var slot = OpenSlot(first, parts: [new SlotPart(0, "yoga", first, 45), new SlotPart(1, "breathwork", second, 45)]);

        slot.ReportLeaderCannotCome(second, Now);

        Assert.Equal(Now, slot.LeaderCannotComeAtUtc);
    }

    [Fact]
    public void AClassThatHasBegun_IsRefused()
    {
        var maria = StudioInstructorId.New();
        var slot = OpenSlot(maria);

        Assert.Equal("schedule.class_already_started", KeyOf(() => slot.ReportLeaderCannotCome(maria, Start.AddMinutes(1))));
    }

    [Fact]
    public void ACancelledClass_IsRefused()
    {
        var maria = StudioInstructorId.New();
        var slot = OpenSlot(maria);
        slot.Cancel("sick", Now);

        Assert.Throws<InvalidOperationException>(() => slot.ReportLeaderCannotCome(maria, Now));
    }

    [Fact]
    public void ADraftClass_IsRefused()
    {
        var maria = StudioInstructorId.New();
        var slot = ScheduleSlot.Create(TenantId.New(), "Практика", Range, 10, "yoga", HallId.New(), maria);

        Assert.Equal("schedule.slot_not_replaceable", KeyOf(() => slot.ReportLeaderCannotCome(maria, Now)));
    }

    [Fact]
    public void WhenTheHostPutsSomeoneElseIn_TheReportIsAnswered()
    {
        var maria = StudioInstructorId.New();
        var olena = StudioInstructorId.New();
        var slot = OpenSlot(maria);
        slot.ReportLeaderCannotCome(maria, Now);

        slot.ReplaceLeader(olena, Now.AddHours(1));

        Assert.Null(slot.LeaderCannotComeAtUtc);
    }
}

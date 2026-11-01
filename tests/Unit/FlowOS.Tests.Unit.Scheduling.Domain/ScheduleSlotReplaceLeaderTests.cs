// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// DEC-255 D21-K9/S6 / #7427 — the leader of a class that has not begun is replaced, and who was FIRST assigned is kept.
public sealed class ScheduleSlotReplaceLeaderTests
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
    public void ReplaceLeader_ChangesTheLeader_KeepsTheOriginal_AndRaisesTheEvent()
    {
        var maria = StudioInstructorId.New();
        var olena = StudioInstructorId.New();
        var slot = OpenSlot(maria);

        slot.ReplaceLeader(olena, Now);

        Assert.Equal(olena, slot.InstructorId);
        Assert.Equal(maria, slot.OriginalLeaderId);
        Assert.True(slot.LeaderReplaced);
        Assert.Equal(Now, slot.LeaderReplacedAtUtc);
        var replaced = Assert.Single(slot.DomainEvents.OfType<SlotLeaderReplaced>());
        Assert.Equal((maria, maria, olena), (replaced.OriginalLeaderId, replaced.PreviousLeaderId, replaced.NewLeaderId));
        Assert.Single(slot.DomainEvents.OfType<SlotInstructorAssigned>());
    }

    [Fact]
    public void ASecondReplacement_KeepsTheFirstOriginalLeader()
    {
        var maria = StudioInstructorId.New();
        var olena = StudioInstructorId.New();
        var ivan = StudioInstructorId.New();
        var slot = OpenSlot(maria);

        slot.ReplaceLeader(olena, Now);
        slot.ReplaceLeader(ivan, Now);

        Assert.Equal(maria, slot.OriginalLeaderId);
        var last = slot.DomainEvents.OfType<SlotLeaderReplaced>().Last();
        Assert.Equal((maria, olena, ivan), (last.OriginalLeaderId, last.PreviousLeaderId, last.NewLeaderId));
    }

    [Fact]
    public void ReplacingBackToTheOriginal_IsNoLongerMarkedAsReplaced()
    {
        var maria = StudioInstructorId.New();
        var olena = StudioInstructorId.New();
        var slot = OpenSlot(maria);

        slot.ReplaceLeader(olena, Now);
        slot.ReplaceLeader(maria, Now);

        Assert.False(slot.LeaderReplaced);
    }

    [Fact]
    public void AClassNeverReplaced_HasNoOriginalLeader()
        => Assert.Null(OpenSlot(StudioInstructorId.New()).OriginalLeaderId);

    [Fact]
    public void WithParts_OnlyThePartsTheReplacedLeaderLedChange()
    {
        var maria = StudioInstructorId.New();
        var ivan = StudioInstructorId.New();
        var olena = StudioInstructorId.New();
        var slot = OpenSlot(maria, [new SlotPart(0, "yoga", maria, 60), new SlotPart(1, "breathwork", ivan, 30)]);

        slot.ReplaceLeader(olena, Now);

        Assert.Equal(olena, slot.Parts[0].LeaderId);
        Assert.Equal(ivan, slot.Parts[1].LeaderId);
        Assert.Equal(olena, slot.InstructorId);
    }

    [Fact]
    public void AClassWithoutALeader_IsAssignedNotReplaced()
        => Assert.Equal("schedule.no_leader_to_replace", KeyOf(() => OpenSlot(null).ReplaceLeader(StudioInstructorId.New(), Now)));

    [Fact]
    public void TheSameLeader_IsRefused()
    {
        var maria = StudioInstructorId.New();
        Assert.Equal("schedule.leader_unchanged", KeyOf(() => OpenSlot(maria).ReplaceLeader(maria, Now)));
    }

    [Fact]
    public void AClassThatHasBegun_IsRefused()
        => Assert.Equal("schedule.class_already_started",
            KeyOf(() => OpenSlot(StudioInstructorId.New()).ReplaceLeader(StudioInstructorId.New(), Start.AddMinutes(1))));

    [Fact]
    public void ACancelledClass_IsRefused()
    {
        var slot = OpenSlot(StudioInstructorId.New());
        slot.Cancel("host_cancelled", Now);

        Assert.Equal("schedule.class_cancelled", KeyOf(() => slot.ReplaceLeader(StudioInstructorId.New(), Now)));
    }

    [Fact]
    public void ADraft_IsRefused()
    {
        var draft = ScheduleSlot.Create(TenantId.New(), "Практика", Range, 10, "yoga", HallId.New(), StudioInstructorId.New());

        Assert.Equal("schedule.slot_not_replaceable", KeyOf(() => draft.ReplaceLeader(StudioInstructorId.New(), Now)));
    }
}

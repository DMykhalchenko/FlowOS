// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// DEC-229 item 3 / #7345 — a class is an ordered list of parts (discipline, leader, minutes) whose minutes add up to its time.
public sealed class ScheduleSlotPartsTests
{
    private static readonly DateTimeOffset Start = new DateTimeOffset(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeRange Hour = new(Start, Start.AddMinutes(90));

    private static ScheduleSlot Create(IReadOnlyList<SlotPart>? parts, StudioInstructorId? instructor = null, TimeRange? range = null, string discipline = "yoga")
        => ScheduleSlot.Create(TenantId.New(), "Практика", range ?? Hour, 10, discipline, HallId.New(), instructor, parts: parts);

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Fact]
    public void AClassGivenNoParts_HasNone_AndKeepsWorkingAsBefore()
    {
        var slot = Create(parts: null);

        Assert.Empty(slot.Parts);
        Assert.Equal("yoga", slot.Discipline);
    }

    [Fact]
    public void Parts_AreStoredInOrder_AndTheirMinutesAddUpToTheClass()
    {
        var leader = StudioInstructorId.New();
        var slot = Create(
            [new SlotPart(0, "yoga", leader, 60), new SlotPart(1, "breathwork", null, 30)],
            instructor: leader);

        Assert.Equal(2, slot.Parts.Count);
        Assert.Equal("breathwork", slot.Parts[1].Discipline);
        Assert.Equal(90, slot.Parts.Sum(p => p.Minutes));
        Assert.Equal("yoga", slot.Discipline);
        Assert.Equal(leader, slot.InstructorId);
    }

    [Fact]
    public void AOnePartClass_IsAValidClass()
    {
        var slot = Create([new SlotPart(0, "yoga", null, 90)]);

        Assert.Single(slot.Parts);
    }

    [Fact]
    public void PartsThatDoNotAddUpToTheClass_AreRefused()
        => Assert.Equal("schedule.parts_duration_mismatch", KeyOf(() => Create([new SlotPart(0, "yoga", null, 60), new SlotPart(1, "breathwork", null, 20)])));

    [Fact]
    public void AnEmptyList_IsRefused_NotTakenForNoParts()
        => Assert.Equal("schedule.parts_required", KeyOf(() => Create([])));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AnOrderThatIsNotZeroToNMinusOne_IsRefused(int firstOrder)
        => Assert.Equal("schedule.part_order_invalid", KeyOf(() => Create([new SlotPart(firstOrder, "yoga", null, 90)])));

    [Theory]
    [InlineData(0)]
    [InlineData(-30)]
    public void APartWithNoMinutes_IsRefused(int minutes)
        => Assert.Equal("schedule.part_duration_invalid", KeyOf(() => Create([new SlotPart(0, "yoga", null, minutes), new SlotPart(1, "breathwork", null, 90 - minutes)])));

    // Owner 2026-10-28: at most six parts, none shorter than five minutes.
    [Fact]
    public void SevenParts_AreRefused_SixAreNot()
    {
        var range = new TimeRange(Start, Start.AddMinutes(70));
        SlotPart[] Of(int count) => Enumerable.Range(0, count).Select(i => new SlotPart(i, "yoga", null, 70 / count)).ToArray();

        Assert.Equal("schedule.parts_too_many", KeyOf(() => Create([.. Enumerable.Range(0, 7).Select(i => new SlotPart(i, "yoga", null, 10))], range: range)));
        Assert.Equal(6, Create([.. Enumerable.Range(0, 6).Select(i => new SlotPart(i, "yoga", null, i == 0 ? 20 : 10))], range: range).Parts.Count);
        Assert.Equal(7, Of(7).Length);
    }

    [Fact]
    public void APartShorterThanFiveMinutes_IsRefused_FiveIsNot()
    {
        Assert.Equal("schedule.part_too_short", KeyOf(() => Create([new SlotPart(0, "yoga", null, 86), new SlotPart(1, "breathwork", null, 4)])));
        Assert.Equal(2, Create([new SlotPart(0, "yoga", null, 85), new SlotPart(1, "breathwork", null, 5)]).Parts.Count);
    }

    [Fact]
    public void APartWithoutAPractice_IsRefused()
        => Assert.Equal("schedule.part_discipline_required", KeyOf(() => Create([new SlotPart(0, "yoga", null, 60), new SlotPart(1, " ", null, 30)])));

    [Fact]
    public void PartZero_MustNameTheClassesOwnDisciplineAndLeader()
    {
        var leader = StudioInstructorId.New();

        Assert.Equal("schedule.parts_disagree_with_slot", KeyOf(() => Create([new SlotPart(0, "breathwork", null, 90)])));
        Assert.Equal("schedule.parts_disagree_with_slot", KeyOf(() => Create([new SlotPart(0, "yoga", leader, 90)])));
        Assert.Equal("schedule.parts_disagree_with_slot", KeyOf(() => Create([new SlotPart(0, "yoga", null, 90)], instructor: leader)));
    }

    // While parts are stored, part 0 IS the class's discipline and leader and the minutes ARE its length: an edit that moves one of the three alone is refused.
    [Fact]
    public void WithStoredParts_ChangingTheLeaderDisciplineOrLength_IsRefused()
    {
        var leader = StudioInstructorId.New();
        var slot = Create([new SlotPart(0, "yoga", leader, 90)], instructor: leader);

        Assert.Equal("schedule.parts_edit_unsupported", KeyOf(() => slot.AssignInstructor(StudioInstructorId.New())));
        Assert.Equal("schedule.parts_edit_unsupported", KeyOf(() => slot.UpdateDetails("Практика", "breathwork", slot.HallId, 10, null, null)));
        Assert.Equal(
            "schedule.parts_edit_unsupported",
            KeyOf(() => slot.UpdateTimeRange(new TimeRange(Start, Start.AddMinutes(60)), Start.AddDays(-1))));
    }

    [Fact]
    public void WithStoredParts_ARenameAndAMoveOfTheSameLength_StillWork()
    {
        var slot = Create([new SlotPart(0, "yoga", null, 90)]);

        slot.UpdateDetails("Нова назва", "yoga", slot.HallId, 10, null, null);
        slot.UpdateTimeRange(new TimeRange(Start.AddDays(1), Start.AddDays(1).AddMinutes(90)), Start.AddDays(-1));

        Assert.Equal("Нова назва", slot.Title);
        Assert.Single(slot.Parts);
    }

    [Fact]
    public void AClassWithNoParts_KeepsAcceptingEveryEditItAlwaysDid()
    {
        var slot = Create(parts: null);

        slot.AssignInstructor(StudioInstructorId.New());
        slot.UpdateDetails("Практика", "breathwork", slot.HallId, 10, null, null);
        slot.UpdateTimeRange(new TimeRange(Start, Start.AddMinutes(60)), Start.AddDays(-1));

        Assert.Empty(slot.Parts);
    }
}

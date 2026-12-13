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

    // D49-D8 (#7669): at most two DIFFERENT disciplines across the parts; two parts of one discipline are still one.
    [Fact]
    public void ThreeDifferentDisciplines_AreRefused_TwoAreNot_AndTwoPartsOfOneAreOne()
    {
        Assert.Equal("schedule.too_many_disciplines", KeyOf(() => Create(
            [new SlotPart(0, "yoga", null, 30), new SlotPart(1, "breathwork", null, 30), new SlotPart(2, "sound_healing", null, 30)])));

        Assert.Equal(3, Create([new SlotPart(0, "yoga", null, 30), new SlotPart(1, "breathwork", null, 30), new SlotPart(2, "yoga", null, 30)]).Parts.Count);
        Assert.Equal(2, Create([new SlotPart(0, "yoga", null, 45), new SlotPart(1, "yoga", null, 45)]).Parts.Count);
    }

    [Fact]
    public void RenamingPartZeroToAThirdDiscipline_IsRefused_AndChangesNothing()
    {
        var slot = Create([new SlotPart(0, "yoga", null, 30), new SlotPart(1, "breathwork", null, 30), new SlotPart(2, "yoga", null, 30)]);

        Assert.Equal("schedule.too_many_disciplines", KeyOf(() => slot.UpdateDetails("Нова назва", "pilates", slot.HallId, 10, null, null)));

        Assert.Equal("yoga", slot.Discipline);
        Assert.Equal("Практика", slot.Title);
        Assert.Equal("yoga", slot.Parts[0].Discipline);
    }

    [Fact]
    public void AClassWithNoParts_AndAClassWithOneDiscipline_ReadAsBefore()
    {
        Assert.Single(Create(parts: null).EffectiveParts);
        Assert.Single(Create([new SlotPart(0, "yoga", null, 90)]).EffectiveParts);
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

    // While parts are stored, part 0 IS the class's discipline and leader: an edit of either writes both, so the two never disagree.
    [Fact]
    public void WithStoredParts_ChangingTheDiscipline_ChangesPartZero_AndNoOtherPart()
    {
        var slot = Create([new SlotPart(0, "yoga", null, 60), new SlotPart(1, "breathwork", null, 30)]);

        slot.UpdateDetails("Практика", "pilates", slot.HallId, 10, null, null);

        Assert.Equal("pilates", slot.Discipline);
        Assert.Equal(["pilates", "breathwork"], slot.Parts.Select(p => p.Discipline));
    }

    [Fact]
    public void WithStoredParts_TheDisciplineCannotBeEmptied()
    {
        var slot = Create([new SlotPart(0, "yoga", null, 90)]);

        Assert.Equal("schedule.discipline_required", KeyOf(() => slot.UpdateDetails("Практика", " ", slot.HallId, 10, null, null)));
        Assert.Equal("yoga", slot.Parts[0].Discipline);
    }

    // One part simply takes a new length; several have no rule for dividing it, so that edit is refused rather than guessed.
    [Fact]
    public void ANewLength_IsTakenByASinglePart_AndRefusedForSeveral()
    {
        var one = Create([new SlotPart(0, "yoga", null, 90)]);
        var several = Create([new SlotPart(0, "yoga", null, 60), new SlotPart(1, "breathwork", null, 30)]);

        one.UpdateTimeRange(new TimeRange(Start, Start.AddMinutes(60)), Start.AddDays(-1));

        Assert.Equal(60, one.Parts[0].Minutes);
        Assert.Equal("schedule.parts_edit_unsupported", KeyOf(() => several.UpdateTimeRange(new TimeRange(Start, Start.AddMinutes(60)), Start.AddDays(-1))));
    }

    // Owner 2026-10-28: naming a leader fills EVERY part with none; a part already led is not touched.
    [Fact]
    public void AssigningAnInstructor_FillsEveryLeaderlessPart_AndLeavesTheLedOnesAlone()
    {
        var first = StudioInstructorId.New();
        var other = StudioInstructorId.New();
        var slot = Create(
            [new SlotPart(0, "yoga", null, 30), new SlotPart(1, "breathwork", first, 30), new SlotPart(2, "yoga", null, 30)]);

        slot.AssignInstructor(other);

        Assert.Equal([other, first, other], slot.Parts.Select(p => p.LeaderId!.Value));
        Assert.Equal(other, slot.InstructorId);
    }

    [Fact]
    public void AssigningAnInstructor_WhenEveryPartIsLed_IsRefused_AndRaisesNothing()
    {
        var leader = StudioInstructorId.New();
        var slot = Create([new SlotPart(0, "yoga", leader, 90)], instructor: leader);
        slot.ClearDomainEvents();

        Assert.Equal("schedule.parts_all_led", KeyOf(() => slot.AssignInstructor(StudioInstructorId.New())));
        Assert.Empty(slot.DomainEvents);
        Assert.Equal(leader, slot.InstructorId);
    }

    [Fact]
    public void AClaim_FillsTheLeaderlessParts_AndAFullyLedClassIsAlreadyClaimed()
    {
        var claimer = StudioInstructorId.New();
        var slot = Create([new SlotPart(0, "yoga", null, 60), new SlotPart(1, "breathwork", null, 30)]);
        slot.OpenBooking();

        slot.ClaimByPractitioner(claimer);

        Assert.All(slot.Parts, p => Assert.Equal(claimer, p.LeaderId));
        Assert.Equal(claimer, slot.InstructorId);
        Assert.Equal("schedule.slot_already_claimed", KeyOf(() => slot.ClaimByPractitioner(StudioInstructorId.New())));
    }

    // A class given no parts reads as the one part it always was, for every reader — events included.
    [Fact]
    public void AClassWithNoParts_ReadsAsOnePart_AndItsEventsCarryIt()
    {
        var leader = StudioInstructorId.New();
        var slot = Create(parts: null, instructor: leader);

        var part = Assert.Single(slot.EffectiveParts);
        Assert.Equal(new SlotPart(0, "yoga", leader, 90), part);
        var created = Assert.IsType<FlowOS.Modules.Scheduling.Domain.Events.ScheduleCreated>(slot.DomainEvents.First(e => e is FlowOS.Modules.Scheduling.Domain.Events.ScheduleCreated));
        Assert.Equal([part], created.Parts);
    }

    // Outbox JSON written before the field existed has no `Parts`: it still reads, as null.
    [Fact]
    public void AnEventWrittenBeforeTheFieldExisted_StillDeserialises()
    {
        const string old = "{\"TenantId\":null,\"SlotId\":{\"Value\":\"00000000-0000-0000-0000-000000000001\"},\"OccurredAtUtc\":\"2026-10-01T10:00:00+00:00\",\"Title\":\"T\",\"StartUtc\":\"2026-10-02T10:00:00+00:00\",\"EndUtc\":\"2026-10-02T11:00:00+00:00\",\"Location\":\"L\",\"Owner\":{\"Kind\":0,\"Id\":\"00000000-0000-0000-0000-000000000002\"},\"Format\":0}";

        var updated = System.Text.Json.JsonSerializer.Deserialize<FlowOS.Modules.Scheduling.Domain.Events.ScheduleUpdated>(old);

        Assert.NotNull(updated);
        Assert.Null(updated!.Parts);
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

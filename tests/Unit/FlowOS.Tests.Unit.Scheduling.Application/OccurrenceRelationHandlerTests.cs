using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class OccurrenceRelationHandlerTests
{
    private static readonly DateTimeOffset Start = new(2026, 10, 25, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = TenantId.New();
    private readonly FakePersonOccurrenceRelationRepository _rows = new();
    private readonly FakeScheduleSlotRepository _slots = new();
    private readonly FakeStudioInstructorRepository _instructors = new();
    private readonly OccurrenceRelationHandler _handler;
    private ScheduleSlotId _slot = ScheduleSlotId.New();
    private readonly PlatformActorId _teacher = new(Guid.NewGuid());
    private readonly PlatformActorId _student = new(Guid.NewGuid());

    public OccurrenceRelationHandlerTests()
    {
        _rows.SlotStarts[_slot] = Start;
        _handler = new OccurrenceRelationHandler(_rows, _slots, _instructors, TimeProvider.System);
    }

    private async Task<ScheduleSlot> PublishedSlotAsync(StudioInstructor? instructor = null, SlotOwner? owner = null, bool published = true)
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(Tenant, "Hatha", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", HallId.New(), instructor?.Id, ownedBy: owner);
        if (published)
            slot.OpenBooking();
        await _slots.AddAsync(slot, CancellationToken.None);
        _rows.SlotStarts[slot.Id] = Start;
        _slot = slot.Id;
        return slot;
    }

    private async Task<StudioInstructor> InstructorAsync(PlatformActorId? account)
    {
        var instructor = StudioInstructor.Create(Tenant, "Olena");
        if (account is { } linked)
            instructor.LinkActor(linked);
        await _instructors.AddAsync(instructor, CancellationToken.None);
        return instructor;
    }

    private Task Sync() => _handler.HandleAsync(new SyncOccurrenceLeadersCommand(_slot), CancellationToken.None);

    private Task Set(PlatformActorId actor, OccurrenceRelationFlags flag, ScheduleSlotId? slot = null) =>
        _handler.HandleAsync(new SetOccurrenceRelationCommand(actor, slot ?? _slot, flag), CancellationToken.None);

    private Task Clear(PlatformActorId actor, OccurrenceRelationFlags flag) =>
        _handler.HandleAsync(new ClearOccurrenceRelationCommand(actor, _slot, flag), CancellationToken.None);

    [Fact]
    public async Task Set_WritesOneRowWithTheStartOfTheSlot()
    {
        await Set(_student, OccurrenceRelationFlags.Booked);

        var row = Assert.Single(_rows.Rows);
        Assert.Equal((_student, _slot, OccurrenceRelationFlags.Booked, Start), (row.ActorId, row.SlotId, row.Flags, row.StartUtc));
    }

    [Fact]
    public async Task Set_IsIdempotentOnRedelivery()
    {
        await Set(_student, OccurrenceRelationFlags.Booked);
        await Set(_student, OccurrenceRelationFlags.Booked);

        Assert.Equal(OccurrenceRelationFlags.Booked, Assert.Single(_rows.Rows).Flags);
    }

    [Fact]
    public async Task Set_TwoRelationsOfOnePerson_ShareOneRow()
    {
        await Set(_teacher, OccurrenceRelationFlags.Leads);
        await Set(_teacher, OccurrenceRelationFlags.Booked);

        Assert.Equal(OccurrenceRelationFlags.Leads | OccurrenceRelationFlags.Booked, Assert.Single(_rows.Rows).Flags);
    }

    [Fact]
    public async Task Set_ForAnUnknownSlot_WritesNothing()
    {
        await Set(_student, OccurrenceRelationFlags.Booked, ScheduleSlotId.New());

        Assert.Empty(_rows.Rows);
    }

    [Fact]
    public async Task Clear_RemovesTheFlag_AndTheRowWhenNothingIsLeft()
    {
        await Set(_teacher, OccurrenceRelationFlags.Leads);
        await Set(_teacher, OccurrenceRelationFlags.Booked);

        await Clear(_teacher, OccurrenceRelationFlags.Booked);
        Assert.Equal(OccurrenceRelationFlags.Leads, Assert.Single(_rows.Rows).Flags);

        await Clear(_teacher, OccurrenceRelationFlags.Leads);
        Assert.Empty(_rows.Rows);
    }

    [Fact]
    public async Task Clear_OfARelationThatWasNeverSet_IsANoOp()
    {
        await Clear(_student, OccurrenceRelationFlags.Waitlisted);

        Assert.Empty(_rows.Rows);
    }

    [Fact]
    public async Task Sync_MakesTheLinkedInstructorTheLeader()
    {
        var instructor = await InstructorAsync(_teacher);
        await PublishedSlotAsync(instructor);

        await Sync();

        var row = Assert.Single(_rows.Rows);
        Assert.Equal((_teacher, OccurrenceRelationFlags.Leads), (row.ActorId, row.Flags));
    }

    [Fact]
    public async Task Sync_MakesAPractitionerOwnerTheLeader_AndKeepsThemWhenAnUnlinkedInstructorIsPutOn()
    {
        var owner = PlatformActorId.New();
        var instructor = await InstructorAsync(null);
        await PublishedSlotAsync(instructor, SlotOwner.Practitioner(owner));

        await Sync();

        Assert.Equal(owner, Assert.Single(_rows.Rows).ActorId);
    }

    // DEC-377's open point, proved: a confirmed hosting request makes a slot OWNED by the studio with the visiting teacher recorded on it,
    // and that teacher is the one who leads it.
    [Fact]
    public async Task Sync_OfAConfirmedHostedClass_MakesTheVisitingTeacherTheLeader_NotTheStudio()
    {
        var now = DateTimeOffset.UtcNow;
        var slot = ScheduleSlot.CreateHostedClass(
            Tenant, _teacher, "Hatha", new TimeRange(now.AddDays(2), now.AddDays(2).AddHours(1)), 10, "Hatha", HallId.New(), 12, null, null, null,
            ScheduleEventType.Class, "Hall", false, ClassFormat.InPerson, null, PaymentTerms.Default, now);
        slot.OpenBooking();
        await _slots.AddAsync(slot, CancellationToken.None);
        _rows.SlotStarts[slot.Id] = now.AddDays(2);
        _slot = slot.Id;

        await Sync();

        var row = Assert.Single(_rows.Rows);
        Assert.Equal((_teacher, OccurrenceRelationFlags.Leads), (row.ActorId, row.Flags));
    }

    [Fact]
    public async Task Sync_MovesLeadsToTheCurrentInstructor_WhoeverLedBefore()
    {
        var previous = PlatformActorId.New();
        var instructor = await InstructorAsync(_teacher);
        await PublishedSlotAsync(instructor);
        await Set(previous, OccurrenceRelationFlags.Leads);
        await Set(previous, OccurrenceRelationFlags.Booked);

        await Sync();

        Assert.Equal(OccurrenceRelationFlags.Leads, _rows.Rows.Single(r => r.ActorId == _teacher).Flags);
        Assert.Equal(OccurrenceRelationFlags.Booked, _rows.Rows.Single(r => r.ActorId == previous).Flags);
    }

    // The review finding: a retried OLDER event must not put an old leader back, because the answer is read from the slot as it is now.
    [Fact]
    public async Task Sync_RunTwice_OrAfterALaterChange_ReadsTheSlotNotTheEvent()
    {
        var first = PlatformActorId.New();
        var second = PlatformActorId.New();
        var a = await InstructorAsync(first);
        var b = await InstructorAsync(second);
        var slot = await PublishedSlotAsync(a);
        await Sync();
        slot.AssignInstructor(b.Id);
        await Sync();

        await Sync();

        Assert.Equal(second, Assert.Single(_rows.Rows).ActorId);
    }

    [Fact]
    public async Task Sync_OfADraftOrAnUnknownSlot_LeavesNobodyLeading()
    {
        var instructor = await InstructorAsync(_teacher);
        await PublishedSlotAsync(instructor, published: false);

        await Sync();
        Assert.Empty(_rows.Rows);

        _slot = ScheduleSlotId.New();
        await Sync();
        Assert.Empty(_rows.Rows);
    }

    [Fact]
    public async Task SyncComingLeadersOfInstructor_RereadsEveryComingClassTheyLead()
    {
        var instructor = await InstructorAsync(_teacher);
        await PublishedSlotAsync(instructor);
        _rows.ComingLedBy[instructor.Id] = [_slot];

        await _handler.HandleAsync(new SyncComingLeadersOfInstructorCommand(instructor.Id), CancellationToken.None);
        Assert.Equal(_teacher, Assert.Single(_rows.Rows).ActorId);

        instructor.Unlink();
        await _handler.HandleAsync(new SyncComingLeadersOfInstructorCommand(instructor.Id), CancellationToken.None);
        Assert.Empty(_rows.Rows);
    }

    [Fact]
    public async Task Remove_ForACancelledSlot_ClearsEveryPerson_AndTouchesNoOtherSlot()
    {
        var other = ScheduleSlotId.New();
        _rows.SlotStarts[other] = Start.AddDays(1);
        await Set(_teacher, OccurrenceRelationFlags.Leads);
        await Set(_student, OccurrenceRelationFlags.Booked);
        await Set(_student, OccurrenceRelationFlags.Booked, other);

        await _handler.HandleAsync(new RemoveOccurrenceRelationsCommand(_slot), CancellationToken.None);

        Assert.Equal(other, Assert.Single(_rows.Rows).SlotId);
    }

    [Fact]
    public async Task RefreshStart_MovesEveryRowOfTheSlot()
    {
        await Set(_teacher, OccurrenceRelationFlags.Leads);
        await Set(_student, OccurrenceRelationFlags.Booked);
        _rows.SlotStarts[_slot] = Start.AddHours(3);

        await _handler.HandleAsync(new RefreshOccurrenceStartCommand(_slot), CancellationToken.None);

        Assert.All(_rows.Rows, r => Assert.Equal(Start.AddHours(3), r.StartUtc));
    }

    [Fact]
    public async Task Merge_MovesTheRetiredAccountsRowsToTheSurvivor_JoiningFlagsOfAnOccurrenceBothHad()
    {
        var other = ScheduleSlotId.New();
        _rows.SlotStarts[other] = Start.AddDays(1);
        var survivor = new PlatformActorId(Guid.NewGuid());
        await Set(survivor, OccurrenceRelationFlags.Leads);
        await Set(_student, OccurrenceRelationFlags.Booked);
        await Set(_student, OccurrenceRelationFlags.Waitlisted, other);

        await _handler.HandleAsync(new ReassignOccurrenceRelationsOnMergeCommand(survivor.Value, _student.Value), CancellationToken.None);

        Assert.DoesNotContain(_rows.Rows, r => r.ActorId == _student);
        Assert.Equal(OccurrenceRelationFlags.Leads | OccurrenceRelationFlags.Booked, _rows.Rows.Single(r => r.ActorId == survivor && r.SlotId == _slot).Flags);
        Assert.Equal(OccurrenceRelationFlags.Waitlisted, _rows.Rows.Single(r => r.ActorId == survivor && r.SlotId == other).Flags);
    }

    [Fact]
    public async Task Erase_RemovesEveryRowOfThePerson_AndOnlyTheirs()
    {
        await Set(_teacher, OccurrenceRelationFlags.Leads);
        await Set(_student, OccurrenceRelationFlags.Booked);

        await _handler.HandleAsync(new EraseOccurrenceRelationsCommand(_student), CancellationToken.None);

        Assert.Equal(_teacher, Assert.Single(_rows.Rows).ActorId);
    }
}

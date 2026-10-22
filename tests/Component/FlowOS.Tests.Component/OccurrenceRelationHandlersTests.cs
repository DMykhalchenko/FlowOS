using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Events;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using NSubstitute;

namespace FlowOS.Tests.Component;

// DEC-377 / #8294 — the Scheduling side of the person · occurrence read model. Every payload is produced by SERIALIZING THE REAL
// EVENT, never by hand-writing the JSON the handler expects: the two sides are a record in one place and a private decoder in
// another, joined by nothing the compiler checks.
public sealed class OccurrenceRelationHandlersTests
{
    private static readonly DateTimeOffset Start = new(2026, 10, 25, 9, 0, 0, TimeSpan.Zero);
    private readonly TenantId _tenant = TenantId.New();
    private ScheduleSlotId _slot = ScheduleSlotId.New();
    private readonly FakePersonOccurrenceRelationRepository _rows = new();
    private readonly OccurrenceRelationHandler _relations;
    private readonly IStudioInstructorRepository _instructors = Substitute.For<IStudioInstructorRepository>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly Dictionary<ScheduleSlotId, ScheduleSlot> _known = [];
    private readonly Dictionary<StudioInstructorId, StudioInstructor> _people = [];

    public OccurrenceRelationHandlersTests()
    {
        _rows.SlotStarts[_slot] = Start;
        _slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(ci => Task.FromResult(_known.GetValueOrDefault(ci.Arg<ScheduleSlotId>())));
        _instructors.FindAsync(Arg.Any<StudioInstructorId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult(_people.GetValueOrDefault(ci.Arg<StudioInstructorId>())));
        _relations = new OccurrenceRelationHandler(_rows, _slots, _instructors, TimeProvider.System);
    }

    private static OutboxMessage Message(object domainEvent, TenantId? tenant = null) =>
        OutboxMessage.For(tenant, domainEvent.GetType().FullName!, JsonSerializer.Serialize(domainEvent, domainEvent.GetType()), DateTimeOffset.UtcNow);

    private ScheduleCreated Created(SlotOwner owner) =>
        new(_tenant, _slot, DateTimeOffset.UtcNow, 10, "Hatha", Start, Start.AddHours(1), "Hall", null, owner);

    // A published slot that really exists under _slot, so the handlers re-read it the way the drain does.
    private ScheduleSlot Published(SlotOwner owner, StudioInstructor? instructor = null)
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(_tenant, "Hatha", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", HallId.New(), instructor?.Id, ownedBy: owner);
        slot.OpenBooking();
        _slot = slot.Id;
        _rows.SlotStarts[_slot] = Start;
        _known[_slot] = slot;
        return slot;
    }

    private StudioInstructor Instructor(PlatformActorId? account)
    {
        var instructor = StudioInstructor.Create(_tenant, "Olena");
        if (account is { } linked)
            instructor.LinkActor(linked);
        _people[instructor.Id] = instructor;
        return instructor;
    }

    [Fact]
    public async Task ScheduleCreated_OfAPractitionersOwnClass_MakesThePractitionerItsLeader()
    {
        var practitioner = PlatformActorId.New();
        Published(SlotOwner.Practitioner(practitioner));

        await new ScheduleCreatedOccurrenceRelationHandler(_relations)
            .HandleAsync(Message(Created(SlotOwner.Practitioner(practitioner))), CancellationToken.None);

        var row = Assert.Single(_rows.Rows);
        Assert.Equal((practitioner, _slot, OccurrenceRelationFlags.Leads), (row.ActorId, row.SlotId, row.Flags));
    }

    [Fact]
    public async Task ScheduleCreated_OfAStudiosClass_LeavesTheLeaderToTheInstructor()
    {
        Published(SlotOwner.Studio(_tenant));

        await new ScheduleCreatedOccurrenceRelationHandler(_relations)
            .HandleAsync(Message(Created(SlotOwner.Studio(_tenant))), CancellationToken.None);

        Assert.Empty(_rows.Rows);
    }

    [Fact]
    public async Task ScheduleUpdated_MovesTheStartOfEveryRowOfTheSlot()
    {
        var teacher = PlatformActorId.New();
        await _relations.HandleAsync(new SetOccurrenceRelationCommand(teacher, _slot, OccurrenceRelationFlags.Leads), CancellationToken.None);
        _rows.SlotStarts[_slot] = Start.AddHours(2);
        var updated = new ScheduleUpdated(_tenant, _slot, DateTimeOffset.UtcNow, "Hatha", Start.AddHours(2), Start.AddHours(3), "Hall", SlotOwner.Studio(_tenant));

        await new ScheduleUpdatedOccurrenceRelationHandler(_relations).HandleAsync(Message(updated), CancellationToken.None);

        Assert.Equal(Start.AddHours(2), Assert.Single(_rows.Rows).StartUtc);
    }

    [Fact]
    public async Task ClassCancelled_ClearsEveryPersonOfTheSlot()
    {
        await _relations.HandleAsync(new SetOccurrenceRelationCommand(PlatformActorId.New(), _slot, OccurrenceRelationFlags.Leads), CancellationToken.None);
        await _relations.HandleAsync(new SetOccurrenceRelationCommand(PlatformActorId.New(), _slot, OccurrenceRelationFlags.Booked), CancellationToken.None);

        await new ClassCancelledOccurrenceRelationHandler(_relations)
            .HandleAsync(Message(new ClassCancelled(_tenant, _slot, DateTimeOffset.UtcNow, "host_cancelled", true)), CancellationToken.None);

        Assert.Empty(_rows.Rows);
    }

    [Fact]
    public async Task SlotInstructorAssigned_GivesLeadsToTheLinkedInstructor_AndTakesItFromThePreviousOne()
    {
        var previous = PlatformActorId.New();
        var linked = PlatformActorId.New();
        var instructor = Instructor(linked);
        Published(SlotOwner.Studio(_tenant), instructor);
        await _relations.HandleAsync(new SetOccurrenceRelationCommand(previous, _slot, OccurrenceRelationFlags.Leads), CancellationToken.None);

        await new SlotInstructorAssignedOccurrenceRelationHandler(_relations)
            .HandleAsync(Message(new SlotInstructorAssigned(_tenant, _slot, instructor.Id, DateTimeOffset.UtcNow)), CancellationToken.None);

        var row = Assert.Single(_rows.Rows);
        Assert.Equal((linked, OccurrenceRelationFlags.Leads), (row.ActorId, row.Flags));
    }

    // The review finding: a practitioner claiming an open class raises SlotClaimedByPractitioner and NOT SlotInstructorAssigned.
    [Fact]
    public async Task SlotClaimedByPractitioner_GivesLeadsToTheClaimant()
    {
        var claimant = PlatformActorId.New();
        var instructor = Instructor(claimant);
        Published(SlotOwner.Studio(_tenant), instructor);

        await new SlotClaimedByPractitionerOccurrenceRelationHandler(_relations)
            .HandleAsync(Message(new SlotClaimedByPractitioner(_tenant, _slot, instructor.Id, DateTimeOffset.UtcNow)), CancellationToken.None);

        Assert.Equal(claimant, Assert.Single(_rows.Rows).ActorId);
    }

    [Fact]
    public async Task SlotInstructorAssigned_ToAnInstructorWithNoAccount_LeavesNobodyLeading()
    {
        var unlinked = Instructor(null);
        Published(SlotOwner.Studio(_tenant), unlinked);
        await _relations.HandleAsync(new SetOccurrenceRelationCommand(PlatformActorId.New(), _slot, OccurrenceRelationFlags.Leads), CancellationToken.None);

        await new SlotInstructorAssignedOccurrenceRelationHandler(_relations)
            .HandleAsync(Message(new SlotInstructorAssigned(_tenant, _slot, unlinked.Id, DateTimeOffset.UtcNow)), CancellationToken.None);

        Assert.Empty(_rows.Rows);
    }

    [Fact]
    public async Task InstructorActorLinked_AndUnlinked_RereadTheComingClassesOfTheInstructor()
    {
        var actor = PlatformActorId.New();
        var instructor = Instructor(actor);
        Published(SlotOwner.Studio(_tenant), instructor);
        _rows.ComingLedBy[instructor.Id] = [_slot];

        await new InstructorActorLinkedOccurrenceRelationHandler(_relations)
            .HandleAsync(Message(new InstructorActorLinked(_tenant, instructor.Id, actor, DateTimeOffset.UtcNow)), CancellationToken.None);
        Assert.Equal(actor, Assert.Single(_rows.Rows).ActorId);

        instructor.Unlink();
        await new InstructorActorUnlinkedOccurrenceRelationHandler(_relations)
            .HandleAsync(Message(new InstructorActorUnlinked(_tenant, instructor.Id, actor, DateTimeOffset.UtcNow)), CancellationToken.None);
        Assert.Empty(_rows.Rows);
    }

    [Fact]
    public async Task PlatformAccountsMerged_MovesTheRetiredAccountsRowsToTheSurvivor()
    {
        var survivor = PlatformActorId.New();
        var retired = PlatformActorId.New();
        await _relations.HandleAsync(new SetOccurrenceRelationCommand(retired, _slot, OccurrenceRelationFlags.Booked), CancellationToken.None);

        await new PlatformAccountsMergedOccurrenceRelationHandler(_relations).HandleAsync(
            Message(new PlatformAccountsMerged(survivor.Value, retired.Value, Guid.NewGuid(), PlatformActorId.New(), DateTimeOffset.UtcNow)),
            CancellationToken.None);

        Assert.Equal(survivor, Assert.Single(_rows.Rows).ActorId);
    }

    [Theory]
    [InlineData(PrivacyRequestType.AccountDeletion, 0)]
    [InlineData(PrivacyRequestType.DataExport, 1)]
    public async Task PrivacyRequestCompleted_ErasesTheRowsOnlyForAnAccountDeletion(PrivacyRequestType type, int rowsLeft)
    {
        var person = PlatformActorId.New();
        await _relations.HandleAsync(new SetOccurrenceRelationCommand(person, _slot, OccurrenceRelationFlags.Booked), CancellationToken.None);

        await new OccurrenceRelationAccountErasureHandler(_relations).HandleAsync(
            Message(new PrivacyRequestCompleted(person, PrivacyRequestId.New(), type, "operator", DateTimeOffset.UtcNow)),
            CancellationToken.None);

        Assert.Equal(rowsLeft, _rows.Rows.Count);
    }
}

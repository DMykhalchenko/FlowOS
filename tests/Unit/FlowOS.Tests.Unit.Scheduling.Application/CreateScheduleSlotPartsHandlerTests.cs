using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// DEC-229 item 3 / #7345 — the boundary half of the parts rules: every part's practice is in the taxonomy and every named leader is on THIS studio's roster.
public sealed class CreateScheduleSlotPartsHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Start = new DateTimeOffset(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddMinutes(90);

    private sealed record Fixture(FakeScheduleSlotRepository Repo, FakeStudioInstructorRepository Roster, StudioInstructor Leader, CreateScheduleSlotHandler Handler, FakeHallRepository Halls);

    private static async Task<Fixture> SeedAsync(FlowOS.BuildingBlocks.Domain.Taxonomy.IDisciplineTaxonomyReader? taxonomy = null, bool withRoster = true)
    {
        var halls = new FakeHallRepository();
        await halls.AddAsync(Hall.Create(Tenant, "Default Studio Space", 100), CancellationToken.None);
        var roster = new FakeStudioInstructorRepository();
        var leader = StudioInstructor.Create(Tenant, "Марія");
        await roster.AddAsync(leader, CancellationToken.None);
        var repo = new FakeScheduleSlotRepository();
        var reader = taxonomy ?? new FakeDisciplineTaxonomyReader();
        var handler = new CreateScheduleSlotHandler(repo, halls, reader, new FakeLeasedHostGrantRepository(), roster: withRoster ? roster : null);
        return new Fixture(repo, roster, leader, handler, halls);
    }

    private sealed class OnlyYoga : FlowOS.BuildingBlocks.Domain.Taxonomy.IDisciplineTaxonomyReader
    {
        public bool TryGetElement(string disciplineName, out string element)
        {
            element = "Wood";
            return disciplineName == "yoga";
        }

        public IReadOnlyList<FlowOS.BuildingBlocks.Domain.Taxonomy.DisciplineTaxonomyEntry> GetAll() => [];
    }

    private static CreateScheduleSlotCommand Command(StudioInstructorId? instructor, params SlotPartInput[] parts) =>
        new(Tenant, "Практика", Start, End, 10, "yoga", InstructorId: instructor, Parts: parts);

    private static async Task<string> KeyOfAsync(Func<Task> act) => (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    [Fact]
    public async Task APartedClass_IsCreated_WithItsPartsInOrder()
    {
        var f = await SeedAsync();

        var dto = await f.Handler.HandleAsync(
            Command(f.Leader.Id, new SlotPartInput("yoga", f.Leader.Id, 60), new SlotPartInput("breathwork", null, 30)), CancellationToken.None);

        var slot = await f.Repo.FindAsync(new ScheduleSlotId(dto.Id), Tenant, CancellationToken.None);
        Assert.Equal(["yoga", "breathwork"], slot!.Parts.Select(p => p.Discipline));
        Assert.Equal([0, 1], slot.Parts.Select(p => p.Order));
    }

    // The readers get parts either way: a class given none is the one part its discipline and leader describe.
    [Fact]
    public async Task TheDto_CarriesThePartsOfAPartedClass_AndTheOnePartOfAClassWithNone()
    {
        var f = await SeedAsync();

        var parted = await f.Handler.HandleAsync(
            Command(f.Leader.Id, new SlotPartInput("yoga", f.Leader.Id, 60), new SlotPartInput("breathwork", null, 30)), CancellationToken.None);
        var plain = await f.Handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "Практика", Start.AddDays(1), End.AddDays(1), 10, "yoga", InstructorId: f.Leader.Id), CancellationToken.None);

        Assert.Equal([("yoga", 60), ("breathwork", 30)], parted.Parts!.Select(p => (p.Discipline, p.Minutes)));
        var one = Assert.Single(plain.Parts!);
        Assert.Equal(("yoga", f.Leader.Id.Value, 90), (one.Discipline, one.LeaderId, one.Minutes));
    }

    [Fact]
    public async Task ACommandWithNoParts_IsTodaysCreate()
    {
        var f = await SeedAsync();

        var dto = await f.Handler.HandleAsync(new CreateScheduleSlotCommand(Tenant, "Практика", Start, End, 10, "yoga"), CancellationToken.None);

        var slot = await f.Repo.FindAsync(new ScheduleSlotId(dto.Id), Tenant, CancellationToken.None);
        Assert.Empty(slot!.Parts);
    }

    [Fact]
    public async Task APartWithAnUnknownPractice_IsRefused_EvenWhenTheClassesOwnIsKnown()
    {
        var f = await SeedAsync(new OnlyYoga());

        Assert.Equal(
            "schedule.discipline_unknown",
            await KeyOfAsync(() => f.Handler.HandleAsync(Command(null, new SlotPartInput("yoga", null, 60), new SlotPartInput("alchemy", null, 30)), CancellationToken.None)));
    }

    [Fact]
    public async Task ALeaderWhoIsNotOnThisStudiosRoster_IsRefused()
    {
        var f = await SeedAsync();
        var stranger = StudioInstructorId.New();

        Assert.Equal(
            "schedule.part_leader_not_on_roster",
            await KeyOfAsync(() => f.Handler.HandleAsync(Command(stranger, new SlotPartInput("yoga", stranger, 90)), CancellationToken.None)));
    }

    // Tenant isolation: the leader is on ANOTHER studio's roster, and a roster entry belongs to exactly one studio.
    [Fact]
    public async Task ALeaderFromAnotherStudiosRoster_IsRefused()
    {
        var f = await SeedAsync();
        var otherStudio = StudioInstructor.Create(TenantId.New(), "Чужа");
        await f.Roster.AddAsync(otherStudio, CancellationToken.None);

        Assert.Equal(
            "schedule.part_leader_not_on_roster",
            await KeyOfAsync(() => f.Handler.HandleAsync(Command(otherStudio.Id, new SlotPartInput("yoga", otherStudio.Id, 90)), CancellationToken.None)));
    }

    [Fact]
    public async Task ALeaderOfALaterPart_MustBeOnTheRosterToo()
    {
        var f = await SeedAsync();
        var stranger = StudioInstructorId.New();

        Assert.Equal(
            "schedule.part_leader_not_on_roster",
            await KeyOfAsync(() => f.Handler.HandleAsync(
                Command(f.Leader.Id, new SlotPartInput("yoga", f.Leader.Id, 60), new SlotPartInput("breathwork", stranger, 30)), CancellationToken.None)));
    }

    // A handler built with no roster has nothing to check a leader against, so it refuses rather than skipping the rule.
    [Fact]
    public async Task WithNoRoster_ALeaderIsRefused_NotWaved()
    {
        var f = await SeedAsync(withRoster: false);

        Assert.Equal(
            "schedule.part_leader_not_on_roster",
            await KeyOfAsync(() => f.Handler.HandleAsync(Command(f.Leader.Id, new SlotPartInput("yoga", f.Leader.Id, 90)), CancellationToken.None)));
    }

    [Fact]
    public async Task ALeaderAlreadyCommittedElsewhere_CannotLeadALaterPart()
    {
        var f = await SeedAsync();
        var second = StudioInstructor.Create(Tenant, "Олена");
        await f.Roster.AddAsync(second, CancellationToken.None);
        // Another hall, so the only thing the two classes share is the person.
        var otherHall = Hall.Create(Tenant, "Другий зал", 100);
        await f.Halls.AddAsync(otherHall, CancellationToken.None);
        await f.Handler.HandleAsync(
            Command(second.Id, new SlotPartInput("yoga", second.Id, 90)) with { HallId = otherHall.Id }, CancellationToken.None);

        var clash = await KeyOfAsync(() => f.Handler.HandleAsync(
            Command(f.Leader.Id, new SlotPartInput("yoga", f.Leader.Id, 60), new SlotPartInput("breathwork", second.Id, 30)), CancellationToken.None));

        Assert.Equal("schedule.instructor_unavailable", clash);
    }

    // Owner 2026-10-28: a leader is committed for the window of THEIR part. Someone who leads only the last half hour of one class is free for the first hour of another.
    [Fact]
    public async Task ALeaderBusyOnlyInsideAnotherPartsWindow_IsFreeBeforeIt_AndRefusedInsideIt()
    {
        var f = await SeedAsync();
        var second = StudioInstructor.Create(Tenant, "Олена");
        await f.Roster.AddAsync(second, CancellationToken.None);
        var otherHall = Hall.Create(Tenant, "Другий зал", 100);
        await f.Halls.AddAsync(otherHall, CancellationToken.None);

        // The other class takes the second leader for the last half hour of our window only.
        await f.Handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "Інше", Start.AddMinutes(60), End, 10, "yoga", HallId: otherHall.Id, InstructorId: second.Id),
            CancellationToken.None);

        // Leading the FIRST 60 minutes: free.
        var free = await f.Handler.HandleAsync(
            Command(second.Id, new SlotPartInput("yoga", second.Id, 60), new SlotPartInput("breathwork", f.Leader.Id, 30)), CancellationToken.None);
        Assert.NotEqual(Guid.Empty, free.Id);

        // Leading the LAST 30 minutes: refused, the person is in the other class then (another hall and another first leader, so the person is the only clash).
        var third = StudioInstructor.Create(Tenant, "Ірина");
        await f.Roster.AddAsync(third, CancellationToken.None);
        var thirdHall = Hall.Create(Tenant, "Третій зал", 100);
        await f.Halls.AddAsync(thirdHall, CancellationToken.None);

        var key = await KeyOfAsync(() => f.Handler.HandleAsync(
            Command(third.Id, new SlotPartInput("yoga", third.Id, 60), new SlotPartInput("breathwork", second.Id, 30)) with { HallId = thirdHall.Id },
            CancellationToken.None));
        Assert.Equal("schedule.instructor_unavailable", key);
    }

    // A class with no studio has no roster: nobody but «the owner leads» (a null leader) is named.
    [Fact]
    public async Task AStudiolessClass_NamesNoLeaderOtherThanTheOwner()
    {
        var f = await SeedAsync();
        var actor = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New();
        var studiolessLeader = StudioInstructorId.New();

        Assert.Equal(
            "schedule.part_leader_requires_studio",
            await KeyOfAsync(() => f.Handler.HandleAsync(
                new CreateScheduleSlotCommand(null, "Практика", Start, End, 10, "yoga", CreatedByActorId: actor, Parts: [new SlotPartInput("yoga", studiolessLeader, 90)]),
                CancellationToken.None)));
    }
}

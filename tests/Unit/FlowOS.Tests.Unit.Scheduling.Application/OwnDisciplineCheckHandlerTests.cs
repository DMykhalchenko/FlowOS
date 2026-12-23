// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// D49-D8 (#7669, DEC-353 item 7) — a class takes its discipline from the list of the person who leads it, decided by the class's OWNER, behind a release flag.
public sealed class OwnDisciplineCheckHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Start = new(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddMinutes(90);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly ITeacherOwnDisciplinesReader _reader = Substitute.For<ITeacherOwnDisciplinesReader>();
    private readonly FakeStudioInstructorRepository _roster = new();
    private readonly FakeScheduleSlotRepository _repo = new();
    private readonly FakeHallRepository _halls = new();

    private static IReleaseFlagGate Flag(bool on)
    {
        var gate = Substitute.For<IReleaseFlagGate>();
        gate.IsEnabled(ReleaseFlags.SchedulingOwnDisciplineCheck).Returns(on);
        return gate;
    }

    private async Task<(CreateScheduleSlotHandler Handler, StudioInstructor Leader)> HandlerAsync(bool flagOn = true, bool wireReader = true, bool linked = true)
    {
        await _halls.AddAsync(Hall.Create(Studio, "Зал", 100), CancellationToken.None);
        var leader = StudioInstructor.Create(Studio, "Марія");
        if (linked)
            leader.LinkActor(_teacher);
        await _roster.AddAsync(leader, CancellationToken.None);
        _reader.GetAsync(_teacher, Arg.Any<CancellationToken>()).Returns(["yoga"]);

        var handler = new CreateScheduleSlotHandler(
            _repo, _halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), roster: _roster,
            ownDisciplines: wireReader ? _reader : null, flags: Flag(flagOn));
        return (handler, leader);
    }

    private static async Task<string> KeyOfAsync(Func<Task> act) => (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    [Fact]
    public async Task AStudioClass_WithADisciplineOutsideTheLeadersList_IsRefused_AndOneInsideItIsNot()
    {
        var (handler, leader) = await HandlerAsync();

        Assert.Equal(
            "schedule.discipline_not_own",
            await KeyOfAsync(() => handler.HandleAsync(new CreateScheduleSlotCommand(Studio, "Практика", Start, End, 10, "pilates", InstructorId: leader.Id), CancellationToken.None)));
        Assert.Equal(0, _repo.Count);

        await handler.HandleAsync(new CreateScheduleSlotCommand(Studio, "Практика", Start, End, 10, "yoga", InstructorId: leader.Id), CancellationToken.None);
        Assert.Equal(1, _repo.Count);
    }

    [Fact]
    public async Task EachPart_IsCheckedAgainstItsOwnLeader()
    {
        var (handler, leader) = await HandlerAsync();

        Assert.Equal(
            "schedule.discipline_not_own",
            await KeyOfAsync(() => handler.HandleAsync(
                new CreateScheduleSlotCommand(Studio, "Практика", Start, End, 10, "yoga", InstructorId: leader.Id,
                    Parts: [new SlotPartInput("yoga", leader.Id, 60), new SlotPartInput("pilates", leader.Id, 30)]), CancellationToken.None)));
    }

    [Fact]
    public async Task APartWithNoLeader_AndALeaderWithNoLinkedAccount_HaveNoListAndAreNotChecked()
    {
        var (handler, leader) = await HandlerAsync(linked: false);

        await handler.HandleAsync(new CreateScheduleSlotCommand(Studio, "Практика", Start, End, 10, "pilates", InstructorId: leader.Id), CancellationToken.None);
        await handler.HandleAsync(new CreateScheduleSlotCommand(Studio, "Практика", Start.AddDays(1), End.AddDays(1), 10, "pilates"), CancellationToken.None);

        Assert.Equal(2, _repo.Count);
        await _reader.DidNotReceiveWithAnyArgs().GetAsync(default, default);
    }

    [Fact]
    public async Task APractitionersClass_IsCheckedAgainstTheOwnersList_WithOrWithoutAStudio()
    {
        var (handler, _) = await HandlerAsync();

        Assert.Equal(
            "schedule.discipline_not_own",
            await KeyOfAsync(() => handler.HandleAsync(
                new CreateScheduleSlotCommand(null, "Практика", Start, End, 10, "pilates", CreatedByActorId: _teacher, Location: "Парк"), CancellationToken.None)));

        await handler.HandleAsync(new CreateScheduleSlotCommand(null, "Практика", Start, End, 10, "yoga", CreatedByActorId: _teacher, Location: "Парк"), CancellationToken.None);
        Assert.Equal(1, _repo.Count);
    }

    [Fact]
    public async Task TheListComparison_IgnoresCase()
    {
        var (handler, _) = await HandlerAsync();
        _reader.GetAsync(_teacher, Arg.Any<CancellationToken>()).Returns(["Yoga"]);

        await handler.HandleAsync(new CreateScheduleSlotCommand(null, "Практика", Start, End, 10, "yoga", CreatedByActorId: _teacher, Location: "Парк"), CancellationToken.None);

        Assert.Equal(1, _repo.Count);
    }

    [Fact]
    public async Task WithTheFlagOff_NothingIsChecked_AndNothingIsRead()
    {
        var (handler, leader) = await HandlerAsync(flagOn: false);

        await handler.HandleAsync(new CreateScheduleSlotCommand(Studio, "Практика", Start, End, 10, "pilates", InstructorId: leader.Id), CancellationToken.None);

        Assert.Equal(1, _repo.Count);
        await _reader.DidNotReceiveWithAnyArgs().GetAsync(default, default);
    }

    [Fact]
    public async Task WithTheFlagOnAndNoReaderWired_TheCheckFailsClosed()
    {
        var (handler, leader) = await HandlerAsync(wireReader: false);

        Assert.Equal(
            "schedule.discipline_not_own",
            await KeyOfAsync(() => handler.HandleAsync(new CreateScheduleSlotCommand(Studio, "Практика", Start, End, 10, "yoga", InstructorId: leader.Id), CancellationToken.None)));
    }

    [Fact]
    public async Task ACopy_IsNotAskedAboutWhatItCarriesOver_ButIsAskedAboutAChange()
    {
        var (handler, leader) = await HandlerAsync();
        var hall = (await _halls.GetByTenantAsync(Studio, CancellationToken.None))[0];
        var source = ScheduleSlot.Create(Studio, "Стара", new TimeRange(Start, End), 10, "Hatha", hall.Id, leader.Id);
        await _repo.AddAsync(source, CancellationToken.None);
        CreateScheduleSlotCommand Copy(string discipline, int day) =>
            new(Studio, "Копія", Start.AddDays(day), End.AddDays(day), 10, discipline, InstructorId: leader.Id, CopiedFrom: source.Id);

        await handler.HandleAsync(Copy("Hatha", 1), CancellationToken.None);
        Assert.Equal("schedule.discipline_not_own", await KeyOfAsync(() => handler.HandleAsync(Copy("pilates", 2), CancellationToken.None)));
        Assert.Equal(2, _repo.Count);
    }

    [Fact]
    public async Task ACopyOfSomebodyElsesClass_SparesNothing()
    {
        var (handler, _) = await HandlerAsync();
        var source = ScheduleSlot.Create(
            null, "Чужа", new TimeRange(Start, End), 10, "pilates", hallId: null, location: "Парк", ownedBy: SlotOwner.Practitioner(PlatformActorId.New()));
        await _repo.AddAsync(source, CancellationToken.None);

        Assert.Equal(
            "schedule.discipline_not_own",
            await KeyOfAsync(() => handler.HandleAsync(
                new CreateScheduleSlotCommand(null, "Копія", Start.AddDays(1), End.AddDays(1), 10, "pilates", CreatedByActorId: _teacher, Location: "Парк", CopiedFrom: source.Id),
                CancellationToken.None)));
    }

    [Fact]
    public async Task ASeries_IsCheckedOnce_BeforeAnyOccurrenceIsWritten()
    {
        await _halls.AddAsync(Hall.Create(Studio, "Зал", 100), CancellationToken.None);
        _reader.GetAsync(_teacher, Arg.Any<CancellationToken>()).Returns(["yoga"]);
        var handler = new CreateSlotSeriesHandler(
            _repo, _halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), ownDisciplines: _reader, roster: _roster, flags: Flag(true));

        var refused = await KeyOfAsync(() => handler.HandleAsync(
            new CreateSlotSeriesCommand(null, "Серія", Start, End, 10, RecurrenceFrequency.Weekly, "pilates", OccurrenceCount: 3, CreatedByActorId: _teacher, Location: "Парк"), CancellationToken.None));

        Assert.Equal("schedule.discipline_not_own", refused);
        Assert.Equal(0, _repo.Count);
    }

    [Fact]
    public async Task AnEdit_AsksTheListOnlyWhenTheDisciplineChanges_SoAnOldClassCanStillBeRetimed()
    {
        var (_, leader) = await HandlerAsync();
        var hall = (await _halls.GetByTenantAsync(Studio, CancellationToken.None))[0];
        _reader.GetAsync(_teacher, Arg.Any<CancellationToken>()).Returns(["yoga"]);
        var slot = ScheduleSlot.Create(Studio, "Стара", new TimeRange(Start, End), 10, "Hatha", hall.Id, leader.Id);
        await _repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(
            _repo, _halls, _roster, new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader(), ownDisciplines: _reader, flags: Flag(true));

        var retitled = await handler.HandleAsync(new UpdateScheduleSlotCommand(Studio, slot.Id, "Нова", Start, End, 10, "Hatha", HallId: hall.Id), CancellationToken.None);
        Assert.Equal("Нова", retitled.Title);
        await _reader.DidNotReceiveWithAnyArgs().GetAsync(default, default);

        Assert.Equal(
            "schedule.discipline_not_own",
            await KeyOfAsync(() => handler.HandleAsync(new UpdateScheduleSlotCommand(Studio, slot.Id, "Нова", Start, End, 10, "pilates", HallId: hall.Id), CancellationToken.None)));

        await handler.HandleAsync(new UpdateScheduleSlotCommand(Studio, slot.Id, "Нова", Start, End, 10, "yoga", HallId: hall.Id), CancellationToken.None);
        Assert.Equal("yoga", (await _repo.FindAsync(slot.Id, Studio, CancellationToken.None))!.Discipline);
    }

    [Fact]
    public async Task AnEditThatNamesANewLeader_IsCheckedAgainstTheNewLeadersList_NotTheOldOne()
    {
        var (_, oldLeader) = await HandlerAsync();
        var hall = (await _halls.GetByTenantAsync(Studio, CancellationToken.None))[0];
        var other = PlatformActorId.New();
        var newLeader = StudioInstructor.Create(Studio, "Олена");
        newLeader.LinkActor(other);
        await _roster.AddAsync(newLeader, CancellationToken.None);
        _reader.GetAsync(other, Arg.Any<CancellationToken>()).Returns(["pilates"]);
        var slot = ScheduleSlot.Create(Studio, "Стара", new TimeRange(Start, End), 10, "yoga", hall.Id, oldLeader.Id);
        await _repo.AddAsync(slot, CancellationToken.None);
        var handler = new UpdateScheduleSlotHandler(
            _repo, _halls, _roster, new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader(), ownDisciplines: _reader, flags: Flag(true));

        // «yoga» is on the old leader's list, not on the new one's: a new leader with the same discipline is asked too.
        Assert.Equal(
            "schedule.discipline_not_own",
            await KeyOfAsync(() => handler.HandleAsync(
                new UpdateScheduleSlotCommand(Studio, slot.Id, "Стара", Start, End, 10, "yoga", HallId: hall.Id, InstructorId: newLeader.Id), CancellationToken.None)));

        await handler.HandleAsync(
            new UpdateScheduleSlotCommand(Studio, slot.Id, "Стара", Start, End, 10, "pilates", HallId: hall.Id, InstructorId: newLeader.Id), CancellationToken.None);
        Assert.Equal("pilates", (await _repo.FindAsync(slot.Id, Studio, CancellationToken.None))!.Discipline);
    }

    // #13378 — the draft of a copy remembers its source, so opening it asks no more than publishing the copy did.
    [Fact]
    public async Task TheDraftOfACopy_Opens_WithTheDisciplineItCarriedOver_AndADraftWithNoSourceDoesNot()
    {
        var (_, leader) = await HandlerAsync();
        var hall = (await _halls.GetByTenantAsync(Studio, CancellationToken.None))[0];
        var source = ScheduleSlot.Create(Studio, "Звук", new TimeRange(Start, End), 10, "meditation", hall.Id, leader.Id);
        await _repo.AddAsync(source, CancellationToken.None);

        var drafts = new CreateScheduleSlotDraftHandler(_repo, _halls);
        var copy = await drafts.HandleAsync(Draft(Start.AddDays(1), source.Id), CancellationToken.None);
        var plain = await drafts.HandleAsync(Draft(Start.AddDays(2), from: null), CancellationToken.None);

        CreateScheduleSlotDraftCommand Draft(DateTimeOffset start, ScheduleSlotId? from) => new(
            Studio, "Копія", StartUtc: start, EndUtc: start.AddMinutes(90), Capacity: 10, Discipline: "meditation",
            HallId: hall.Id, InstructorId: leader.Id, CopiedFrom: from);

        var open = new OpenSlotForBookingHandler(
            _repo, _halls, new FakeDisciplineTaxonomyReader(), ownDisciplines: _reader, roster: _roster, flags: Flag(true));
        await open.HandleAsync(new OpenSlotForBookingCommand(Studio, copy), CancellationToken.None);

        Assert.Equal(ScheduleSlotStatus.BookingOpen, (await _repo.FindAsync(copy, Studio, CancellationToken.None))!.Status);
        Assert.Equal(
            "schedule.discipline_not_own",
            await KeyOfAsync(() => open.HandleAsync(new OpenSlotForBookingCommand(Studio, plain), CancellationToken.None)));
    }
}

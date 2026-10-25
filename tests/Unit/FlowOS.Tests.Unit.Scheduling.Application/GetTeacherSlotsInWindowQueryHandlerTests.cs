using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #6294 — the slots behind the Teacher facet's «Бронювання»/«Черга»: owned ∪ led, any status, never the
// studio's whole book (owner ruling on #6294 Q1).
public sealed class GetTeacherSlotsInWindowQueryHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 9, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset From = Now.AddDays(-7);
    private static readonly DateTimeOffset To = Now.AddDays(7);
    private static readonly HallId Space = HallId.New();

    private static TimeRange At(DateTimeOffset start) => new(start, start.AddHours(1));

    [Fact]
    public async Task Handle_ReturnsOwnedAndLedSlots_IncludingCancelled_AndNothingElse()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var otherTeacher = new PlatformActorId(Guid.NewGuid());
        var mine = StudioInstructor.Create(Studio, "Olena");
        mine.LinkActor(teacher);
        var colleague = StudioInstructor.Create(Studio, "Ihor");

        var venueless = ScheduleSlot.CreateHistoricalFixture(null, "Park Yoga", At(Now.AddDays(1)), 10, "Hatha", null,
            ownedBy: SlotOwner.Practitioner(teacher));
        var hoteling = ScheduleSlot.CreateHistoricalFixture(Studio, "Rented Hall", At(Now.AddDays(2)), 10, "Hatha", Space,
            ownedBy: SlotOwner.Practitioner(teacher));
        var led = ScheduleSlot.CreateHistoricalFixture(Studio, "Led Class", At(Now.AddDays(-1)), 10, "Hatha", Space, mine.Id);
        var ledCancelled = ScheduleSlot.CreateHistoricalFixture(Studio, "Led Cancelled", At(Now.AddDays(3)), 10, "Hatha", Space, mine.Id);
        ledCancelled.Cancel("studio.closed", Now);
        var colleagues = ScheduleSlot.CreateHistoricalFixture(Studio, "Colleague Class", At(Now.AddDays(1)), 10, "Hatha", Space, colleague.Id);
        var anotherTeachersVenueless = ScheduleSlot.CreateHistoricalFixture(null, "Beach Yoga", At(Now.AddDays(1)), 10, "Hatha", null,
            ownedBy: SlotOwner.Practitioner(otherTeacher));
        var outOfWindow = ScheduleSlot.CreateHistoricalFixture(null, "Later Park", At(Now.AddDays(30)), 10, "Hatha", null,
            ownedBy: SlotOwner.Practitioner(teacher));

        var slots = new FakeScheduleSlotRepository();
        foreach (var s in new[] { venueless, hoteling, led, ledCancelled, colleagues, anotherTeachersVenueless, outOfWindow })
            await slots.AddAsync(s, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(mine, CancellationToken.None);
        await instructors.AddAsync(colleague, CancellationToken.None);

        var result = await new GetTeacherSlotsInWindowQueryHandler(slots, instructors)
            .HandleAsync(new GetTeacherSlotsInWindowQuery(teacher, From, To), CancellationToken.None);

        Assert.Equal(["Led Class", "Park Yoga", "Rented Hall", "Led Cancelled"], result.Select(r => r.Title).ToList());
        Assert.Null(result.Single(r => r.Title == "Park Yoga").TenantId);
        Assert.Equal(Studio.Value, result.Single(r => r.Title == "Rented Hall").TenantId);
    }

    // #8266 — her unsent draft of a request to a studio has its own place in «Календар» (GetMyHostingRequestsHandler); here it would be a second row for the same thing.
    [Fact]
    public async Task Handle_LeavesOutTheDraftOfARequestToAStudio_ButKeepsHerOrdinaryDraft()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var slots = new FakeScheduleSlotRepository();
        var create = new FlowOS.Modules.Scheduling.Application.Commands.CreateScheduleSlotDraftHandler(slots, new FakeHallRepository());
        await create.HandleAsync(
            new FlowOS.Modules.Scheduling.Application.Commands.CreateScheduleSlotDraftCommand(
                null, "Request draft", teacher, Now.AddDays(1), Now.AddDays(1).AddHours(1), 10, "Hatha", null, Organizer: SlotOrganizer.HostStudio(Studio)),
            CancellationToken.None);
        await create.HandleAsync(
            new FlowOS.Modules.Scheduling.Application.Commands.CreateScheduleSlotDraftCommand(
                null, "Own draft", teacher, Now.AddDays(2), Now.AddDays(2).AddHours(1), 10, "Hatha", null),
            CancellationToken.None);

        var result = await new GetTeacherSlotsInWindowQueryHandler(slots, new FakeStudioInstructorRepository())
            .HandleAsync(new GetTeacherSlotsInWindowQuery(teacher, From, To), CancellationToken.None);

        Assert.Equal(["Own draft"], result.Select(r => r.Title).ToList());
    }

    [Fact]
    public async Task Handle_TeacherWithNoRosterEntry_StillSeesOwnedSlots()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var venueless = ScheduleSlot.CreateHistoricalFixture(null, "Park Yoga", At(Now.AddDays(1)), 10, "Hatha", null,
            ownedBy: SlotOwner.Practitioner(teacher));
        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(venueless, CancellationToken.None);

        var result = await new GetTeacherSlotsInWindowQueryHandler(slots, new FakeStudioInstructorRepository())
            .HandleAsync(new GetTeacherSlotsInWindowQuery(teacher, From, To), CancellationToken.None);

        Assert.Equal("Park Yoga", Assert.Single(result).Title);
    }
}

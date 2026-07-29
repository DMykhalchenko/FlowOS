using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #3006 — the question every booking entry point asks before creating a Booking. The domain refuses on
// the answer, so a wrong answer here is the whole bug, in either direction: a false negative lets the
// teacher book their own class (the defect), a false positive turns a student away from a class they
// have every right to.
//
// #2719 is why the negative cases are asserted as carefully as the positive one. That defect compared a
// StudioInstructor ROW id against a PlatformActorId — never equal, so the rule it guarded could never
// fire, and nothing failed. A guard that always answers false looks exactly like a guard that works.
public sealed class IsActorSlotInstructorHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Start = new(2025, 6, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly HallId Space = HallId.New();

    [Fact]
    public async Task True_WhenTheActorIsTheSlotsLinkedInstructor()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(Studio, "Olena");
        instructor.LinkActor(actor);

        var result = await AskAsync(instructor, actor);

        Assert.True(result);
    }

    [Fact]
    public async Task False_ForAnyoneElse()
    {
        var instructor = StudioInstructor.Create(Studio, "Olena");
        instructor.LinkActor(new PlatformActorId(Guid.NewGuid()));

        var result = await AskAsync(instructor, new PlatformActorId(Guid.NewGuid()));

        Assert.False(result);
    }

    // DEC-032 — an instructor row with no linked actor is a name on a roster, not a person. There is
    // nobody to refuse, so nobody is refused.
    [Fact]
    public async Task False_WhenTheInstructorHasNoLinkedActor()
    {
        var instructor = StudioInstructor.Create(Studio, "Olena");

        var result = await AskAsync(instructor, new PlatformActorId(Guid.NewGuid()));

        Assert.False(result);
    }

    [Fact]
    public async Task False_WhenTheSlotHasNoInstructorAtAll()
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Morning Hatha", new TimeRange(Start, Start.AddHours(1)), 8, "Hatha", Space);
        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);

        var handler = new IsActorSlotInstructorHandler(slots, new FakeStudioInstructorRepository());
        var result = await handler.HandleAsync(
            new IsActorSlotInstructorQuery(slot.Id, new PlatformActorId(Guid.NewGuid())), CancellationToken.None);

        Assert.False(result);
    }

    [Fact]
    public async Task False_WhenTheSlotDoesNotExist()
    {
        var handler = new IsActorSlotInstructorHandler(new FakeScheduleSlotRepository(), new FakeStudioInstructorRepository());

        var result = await handler.HandleAsync(
            new IsActorSlotInstructorQuery(ScheduleSlotId.New(), new PlatformActorId(Guid.NewGuid())), CancellationToken.None);

        Assert.False(result);
    }

    private static async Task<bool> AskAsync(StudioInstructor instructor, PlatformActorId asking)
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(
            Studio, "Morning Hatha", new TimeRange(Start, Start.AddHours(1)), 8, "Hatha", Space, instructor.Id);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        return await new IsActorSlotInstructorHandler(slots, instructors)
            .HandleAsync(new IsActorSlotInstructorQuery(slot.Id, asking), CancellationToken.None);
    }
}

using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class GetStudentFeedHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2025, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Now.AddHours(1);
    private static readonly DateTimeOffset WindowEnd = Now.AddDays(30);
    private static readonly HallId Space = HallId.New();

    [Fact]
    public async Task GetFeed_TeachersWithLinkedInstructors_ReturnsMatchingOpenSlots()
    {
        var teacherActor = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(Studio, "Yuki Tanaka");
        instructor.LinkActor(teacherActor);

        var openSlot = ScheduleSlot.CreateHistoricalFixture(Studio, "Morning Flow", new TimeRange(Now, Later), 10, "Hatha", Space, instructor.Id);
        openSlot.OpenBooking();

        var draftSlot = ScheduleSlot.CreateHistoricalFixture(Studio, "Evening Flow", new TimeRange(Later, Later.AddHours(1)), 10, "Hatha", Space, instructor.Id);

        var slotRepo = new FakeScheduleSlotRepository();
        await slotRepo.AddAsync(openSlot, CancellationToken.None);
        await slotRepo.AddAsync(draftSlot, CancellationToken.None);

        var instructorRepo = new FakeStudioInstructorRepository();
        await instructorRepo.AddAsync(instructor, CancellationToken.None);

        var handler = new GetStudentFeedHandler(instructorRepo, slotRepo);
        var result = await handler.HandleAsync(
            new GetStudentFeedQuery([teacherActor], Now, WindowEnd), CancellationToken.None);

        Assert.Single(result);
        Assert.Equal(openSlot.Id.Value, result[0].Id);
        Assert.Equal("Yuki Tanaka", result[0].InstructorDisplayName);
        Assert.Equal(Studio.Value, result[0].TenantId);
        // #5597 — the row NAMES the teacher, so it must also say who they are: without the actor id the
        // Web layer has nobody to look a face up for, which is why «Обране» drew a monogram for a teacher
        // whose photo the discovery feed renders one cell away.
        Assert.Equal(teacherActor.Value, result[0].InstructorActorId);
    }

    // The control that keeps the assertion above from passing on the wrong value: the id must be the
    // PLATFORM ACTOR's, not the StudioInstructor row's. The two are different guids for the same person,
    // and a face is keyed by the actor — GetEventDetailQuery carries a note about this exact substitution.
    [Fact]
    public async Task GetFeed_ActorId_IsThePersonsNotTheInstructorRows()
    {
        var teacherActor = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(Studio, "Yuki Tanaka");
        instructor.LinkActor(teacherActor);

        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Morning Flow", new TimeRange(Now, Later), 10, "Hatha", Space, instructor.Id);
        slot.OpenBooking();

        var slotRepo = new FakeScheduleSlotRepository();
        await slotRepo.AddAsync(slot, CancellationToken.None);
        var instructorRepo = new FakeStudioInstructorRepository();
        await instructorRepo.AddAsync(instructor, CancellationToken.None);

        var handler = new GetStudentFeedHandler(instructorRepo, slotRepo);
        var result = await handler.HandleAsync(
            new GetStudentFeedQuery([teacherActor], Now, WindowEnd), CancellationToken.None);

        Assert.NotEqual(instructor.Id.Value, result[0].InstructorActorId);
        Assert.Equal(teacherActor.Value, result[0].InstructorActorId);
    }

    [Fact]
    public async Task GetFeed_NoTeachers_ReturnsEmpty()
    {
        var handler = new GetStudentFeedHandler(new FakeStudioInstructorRepository(), new FakeScheduleSlotRepository());
        var result = await handler.HandleAsync(
            new GetStudentFeedQuery([], Now, WindowEnd), CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetFeed_TeachersWithNoLinkedInstructors_ReturnsEmpty()
    {
        var teacherActor = new PlatformActorId(Guid.NewGuid());
        var unlinkedInstructor = StudioInstructor.Create(Studio, "Staff Member");

        var slotRepo = new FakeScheduleSlotRepository();
        var instructorRepo = new FakeStudioInstructorRepository();
        await instructorRepo.AddAsync(unlinkedInstructor, CancellationToken.None);

        var handler = new GetStudentFeedHandler(instructorRepo, slotRepo);
        var result = await handler.HandleAsync(
            new GetStudentFeedQuery([teacherActor], Now, WindowEnd), CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetFeed_PopulatesCapacityTotalFromSlot()
    {
        var teacherActor = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(Studio, "Kenji");
        instructor.LinkActor(teacherActor);

        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Capacity Test", new TimeRange(Now, Later), 12, "Hatha", Space, instructor.Id);
        slot.OpenBooking();

        var slotRepo = new FakeScheduleSlotRepository();
        await slotRepo.AddAsync(slot, CancellationToken.None);

        var instructorRepo = new FakeStudioInstructorRepository();
        await instructorRepo.AddAsync(instructor, CancellationToken.None);

        var handler = new GetStudentFeedHandler(instructorRepo, slotRepo);
        var result = await handler.HandleAsync(
            new GetStudentFeedQuery([teacherActor], Now, WindowEnd), CancellationToken.None);

        Assert.Single(result);
        Assert.Equal(12, result[0].CapacityTotal);
    }

    [Fact]
    public async Task GetFeed_SlotOutsideWindow_IsExcluded()
    {
        var teacherActor = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(Studio, "Maria");
        instructor.LinkActor(teacherActor);

        var futureStart = WindowEnd.AddDays(1);
        var outOfWindowSlot = ScheduleSlot.CreateHistoricalFixture(Studio, "Late Class", new TimeRange(futureStart, futureStart.AddHours(1)), 10, "Hatha", Space, instructor.Id);
        outOfWindowSlot.OpenBooking();

        var slotRepo = new FakeScheduleSlotRepository();
        await slotRepo.AddAsync(outOfWindowSlot, CancellationToken.None);

        var instructorRepo = new FakeStudioInstructorRepository();
        await instructorRepo.AddAsync(instructor, CancellationToken.None);

        var handler = new GetStudentFeedHandler(instructorRepo, slotRepo);
        var result = await handler.HandleAsync(
            new GetStudentFeedQuery([teacherActor], Now, WindowEnd), CancellationToken.None);

        Assert.Empty(result);
    }
}

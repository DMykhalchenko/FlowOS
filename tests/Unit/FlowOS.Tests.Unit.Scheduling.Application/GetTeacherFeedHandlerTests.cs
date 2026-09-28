using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class GetTeacherFeedHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2025, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Now.AddHours(1);
    private static readonly DateTimeOffset WindowEnd = Now.AddDays(30);
    private static readonly HallId Space = HallId.New();

    [Fact]
    public async Task GetFeed_ReturnsTheTeachersOwnOpenSlots()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(Studio, "Olena");
        instructor.LinkActor(teacher);

        var open = ScheduleSlot.CreateHistoricalFixture(Studio, "Morning Hatha", new TimeRange(Now, Later), 8, "Hatha", Space, instructor.Id);
        open.OpenBooking();
        var draft = ScheduleSlot.CreateHistoricalFixture(Studio, "Draft", new TimeRange(Later, Later.AddHours(1)), 8, "Hatha", Space, instructor.Id);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(open, CancellationToken.None);
        await slots.AddAsync(draft, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetTeacherFeedHandler(instructors, slots);
        var result = await handler.HandleAsync(new GetTeacherFeedQuery(teacher, Now, WindowEnd), CancellationToken.None);

        Assert.Single(result);
        Assert.Equal(open.Id.Value, result[0].Id);
        Assert.Equal("Olena", result[0].InstructorDisplayName);
        Assert.Equal(Studio.Value, result[0].TenantId);
        Assert.Equal(8, result[0].CapacityTotal);
    }

    // #5565 — the projection carried the instructor's display NAME and nothing that identifies them, so
    // the Web layer had no key to resolve their face with and every row it feeds drew the monogram.
    [Fact]
    public async Task GetFeed_CarriesTheInstructorsActor_SoTheirFaceCanBeResolved()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(Studio, "Olena");
        instructor.LinkActor(teacher);

        var open = ScheduleSlot.CreateHistoricalFixture(Studio, "Morning Hatha", new TimeRange(Now, Later), 8, "Hatha", Space, instructor.Id);
        open.OpenBooking();

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(open, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetTeacherFeedHandler(instructors, slots);
        var result = await handler.HandleAsync(new GetTeacherFeedQuery(teacher, Now, WindowEnd), CancellationToken.None);

        Assert.Equal(teacher.Value, Assert.Single(result).InstructorActorId);
    }

    [Fact]
    public async Task GetFeed_ActorNotAnInstructor_ReturnsEmpty()
    {
        var handler = new GetTeacherFeedHandler(new FakeStudioInstructorRepository(), new FakeScheduleSlotRepository());
        var result = await handler.HandleAsync(
            new GetTeacherFeedQuery(new PlatformActorId(Guid.NewGuid()), Now, WindowEnd), CancellationToken.None);

        Assert.Empty(result);
    }

    // #6520 — a practitioner with no StudioInstructor roster entry anywhere still owns their venue-less
    // slot directly (SlotOwner.Practitioner); «Розклад» must show it once it's open for booking, the same
    // way CreateScheduleSlotCommand opens it by default (#3659).
    [Fact]
    public async Task GetFeed_OwnedVenuelessOpenSlot_NoLinkedInstructor_StillAppears()
    {
        var practitioner = new PlatformActorId(Guid.NewGuid());
        var owned = ScheduleSlot.CreateHistoricalFixture(null, "Park Yoga", new TimeRange(Now, Later), 8, "Hatha", null,
            ownedBy: SlotOwner.Practitioner(practitioner));
        owned.OpenBooking();

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(owned, CancellationToken.None);

        var handler = new GetTeacherFeedHandler(new FakeStudioInstructorRepository(), slots);
        var result = await handler.HandleAsync(new GetTeacherFeedQuery(practitioner, Now, WindowEnd), CancellationToken.None);

        Assert.Equal("Park Yoga", Assert.Single(result).Title);
    }

    // A Draft owned slot is not yet "upcoming bookable" — «Розклад»'s own contract, unchanged by #6520.
    [Fact]
    public async Task GetFeed_OwnedVenuelessDraftSlot_Excluded()
    {
        var practitioner = new PlatformActorId(Guid.NewGuid());
        var draft = ScheduleSlot.CreateHistoricalFixture(null, "Unpublished Park Yoga", new TimeRange(Now, Later), 8, "Hatha", null,
            ownedBy: SlotOwner.Practitioner(practitioner));

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(draft, CancellationToken.None);

        var handler = new GetTeacherFeedHandler(new FakeStudioInstructorRepository(), slots);
        var result = await handler.HandleAsync(new GetTeacherFeedQuery(practitioner, Now, WindowEnd), CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetFeed_ExcludesAnotherInstructorsSlots()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var mine = StudioInstructor.Create(Studio, "Olena");
        mine.LinkActor(teacher);
        var other = StudioInstructor.Create(Studio, "Ihor");

        var otherSlot = ScheduleSlot.CreateHistoricalFixture(Studio, "Not Mine", new TimeRange(Now, Later), 8, "Hatha", Space, other.Id);
        otherSlot.OpenBooking();

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(otherSlot, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(mine, CancellationToken.None);
        await instructors.AddAsync(other, CancellationToken.None);

        var handler = new GetTeacherFeedHandler(instructors, slots);
        var result = await handler.HandleAsync(new GetTeacherFeedQuery(teacher, Now, WindowEnd), CancellationToken.None);

        Assert.Empty(result);
    }
}

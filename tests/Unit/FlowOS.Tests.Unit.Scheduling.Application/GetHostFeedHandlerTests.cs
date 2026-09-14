using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class GetHostFeedHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly TenantId OtherStudio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2025, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Now.AddHours(1);
    private static readonly DateTimeOffset WindowEnd = Now.AddDays(30);
    private static readonly HallId Space = HallId.New();

    [Fact]
    public async Task GetFeed_ReturnsStudioOpenSlotsWithInstructorName()
    {
        var instructor = StudioInstructor.Create(Studio, "Maria");
        var open = ScheduleSlot.CreateHistoricalFixture(Studio, "Evening Yin", new TimeRange(Now, Later), 12, "Yin", Space, instructor.Id);
        open.OpenBooking();

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(open, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetHostFeedHandler(slots, instructors);
        var result = await handler.HandleAsync(new GetHostFeedQuery(Studio, Now, WindowEnd), CancellationToken.None);

        Assert.Single(result);
        Assert.Equal(open.Id.Value, result[0].Id);
        Assert.Equal("Maria", result[0].InstructorDisplayName);
        Assert.Equal(12, result[0].CapacityTotal);
    }

    // #5565 — the negative half of the face contract, and the one that can say NO: a studio's roster can
    // hold an instructor who is not a platform actor at all (a name on a schedule, never signed in). Their
    // row must carry NO actor, so the Web layer resolves no face rather than the wrong person's.
    [Fact]
    public async Task GetFeed_AnInstructorWithNoLinkedActor_CarriesNoActor()
    {
        var instructor = StudioInstructor.Create(Studio, "Maria");
        var open = ScheduleSlot.CreateHistoricalFixture(Studio, "Evening Yin", new TimeRange(Now, Later), 12, "Yin", Space, instructor.Id);
        open.OpenBooking();

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(open, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetHostFeedHandler(slots, instructors);
        var result = await handler.HandleAsync(new GetHostFeedQuery(Studio, Now, WindowEnd), CancellationToken.None);

        Assert.Null(Assert.Single(result).InstructorActorId);
    }

    [Fact]
    public async Task GetFeed_AnInstructorWhoIsAnActor_CarriesThatActor()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(Studio, "Maria");
        instructor.LinkActor(teacher);
        var open = ScheduleSlot.CreateHistoricalFixture(Studio, "Evening Yin", new TimeRange(Now, Later), 12, "Yin", Space, instructor.Id);
        open.OpenBooking();

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(open, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetHostFeedHandler(slots, instructors);
        var result = await handler.HandleAsync(new GetHostFeedQuery(Studio, Now, WindowEnd), CancellationToken.None);

        Assert.Equal(teacher.Value, Assert.Single(result).InstructorActorId);
    }

    [Fact]
    public async Task GetFeed_ExcludesOtherTenantsSlots()
    {
        var foreign = ScheduleSlot.CreateHistoricalFixture(OtherStudio, "Foreign", new TimeRange(Now, Later), 8, "Hatha", Space);
        foreign.OpenBooking();

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(foreign, CancellationToken.None);

        var handler = new GetHostFeedHandler(slots, new FakeStudioInstructorRepository());
        var result = await handler.HandleAsync(new GetHostFeedQuery(Studio, Now, WindowEnd), CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetFeed_NoSlots_ReturnsEmpty()
    {
        var handler = new GetHostFeedHandler(new FakeScheduleSlotRepository(), new FakeStudioInstructorRepository());
        var result = await handler.HandleAsync(new GetHostFeedQuery(Studio, Now, WindowEnd), CancellationToken.None);

        Assert.Empty(result);
    }
}

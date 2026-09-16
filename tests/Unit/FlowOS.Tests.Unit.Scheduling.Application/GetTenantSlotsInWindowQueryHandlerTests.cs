using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #5698 — «Заняття»/admin schedule rows carried an instructor NAME nowhere at all before this: the
// projection this handler builds is exactly the join FeedSlotDto already gets from GetHostFeedHandler
// (#5565), applied here so the two slot-shaped rows (SlotFeedItem/ScheduleSlotFeedItem) can finally
// resolve a face instead of leaving InstructorPhotoUrl hardcoded null.
public sealed class GetTenantSlotsInWindowQueryHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2025, 6, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Now.AddHours(1);
    private static readonly DateTimeOffset WindowEnd = Now.AddDays(30);
    private static readonly HallId Space = HallId.New();

    [Fact]
    public async Task HandleAsync_AnInstructorWhoIsAnActor_CarriesTheirNameAndActor()
    {
        var teacher = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(Studio, "Maria");
        instructor.LinkActor(teacher);
        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Evening Yin", new TimeRange(Now, Later), 12, "Yin", Space, instructor.Id);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetTenantSlotsInWindowQueryHandler(slots, instructors);
        var result = await handler.HandleAsync(new GetTenantSlotsInWindowQuery(Studio, Now, WindowEnd), CancellationToken.None);

        var row = Assert.Single(result);
        Assert.Equal("Maria", row.InstructorDisplayName);
        Assert.Equal(teacher.Value, row.InstructorActorId);
    }

    // #5565's negative half, same reasoning here: a roster entry can be a name with nobody signed in
    // behind it, and such a row must carry no actor rather than the wrong person's face.
    [Fact]
    public async Task HandleAsync_AnInstructorWithNoLinkedActor_CarriesTheNameButNoActor()
    {
        var instructor = StudioInstructor.Create(Studio, "Maria");
        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Evening Yin", new TimeRange(Now, Later), 12, "Yin", Space, instructor.Id);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetTenantSlotsInWindowQueryHandler(slots, instructors);
        var result = await handler.HandleAsync(new GetTenantSlotsInWindowQuery(Studio, Now, WindowEnd), CancellationToken.None);

        var row = Assert.Single(result);
        Assert.Equal("Maria", row.InstructorDisplayName);
        Assert.Null(row.InstructorActorId);
    }

    [Fact]
    public async Task HandleAsync_ADraftSlotWithNoInstructor_CarriesNeitherNameNorActor()
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Unassigned", new TimeRange(Now, Later), 12, "Yin", Space);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);

        var handler = new GetTenantSlotsInWindowQueryHandler(slots, new FakeStudioInstructorRepository());
        var result = await handler.HandleAsync(new GetTenantSlotsInWindowQuery(Studio, Now, WindowEnd), CancellationToken.None);

        var row = Assert.Single(result);
        Assert.Equal(string.Empty, row.InstructorDisplayName);
        Assert.Null(row.InstructorActorId);
    }

    [Fact]
    public async Task HandleAsync_NoSlots_ReturnsEmpty()
    {
        var handler = new GetTenantSlotsInWindowQueryHandler(new FakeScheduleSlotRepository(), new FakeStudioInstructorRepository());
        var result = await handler.HandleAsync(new GetTenantSlotsInWindowQuery(Studio, Now, WindowEnd), CancellationToken.None);

        Assert.Empty(result);
    }
}

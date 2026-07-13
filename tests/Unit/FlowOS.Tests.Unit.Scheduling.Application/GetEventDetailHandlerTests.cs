using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class GetEventDetailHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Start = new(2025, 6, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddHours(1);
    private static readonly HallId Space = HallId.New();

    [Fact]
    public async Task ReturnsDetail_WithInstructorName_ResolvedCrossTenant()
    {
        var instructor = StudioInstructor.Create(Studio, "Olena");
        var slot = ScheduleSlot.Create(Studio, "Morning Hatha", new TimeRange(Start, End), 8, "Hatha", Space, instructor.Id);
        slot.OpenBooking();

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetEventDetailHandler(slots, instructors, new FakeHallRepository());
        var result = await handler.HandleAsync(new GetEventDetailQuery(slot.Id), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(slot.Id.Value, result!.SlotId);
        Assert.Equal("Morning Hatha", result.Title);
        Assert.Equal("Olena", result.InstructorDisplayName);
        Assert.Equal(Studio.Value, result.TenantId);
        Assert.Equal(8, result.Capacity);
        Assert.Equal("BookingOpen", result.Status);
    }

    // #2245 — the slot's price flows through to the DTO so EventDetail can render it; null when unset.
    [Fact]
    public async Task SurfacesPriceKopecks_FromSlot()
    {
        var priced = ScheduleSlot.Create(Studio, "Paid Class", new TimeRange(Start, End), 10, "Hatha", Space, instructorId: null, priceKopecks: 25000);
        var free = ScheduleSlot.Create(Studio, "No Price", new TimeRange(Start, End), 10, "Hatha", Space);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(priced, CancellationToken.None);
        await slots.AddAsync(free, CancellationToken.None);

        var handler = new GetEventDetailHandler(slots, new FakeStudioInstructorRepository(), new FakeHallRepository());

        var pricedResult = await handler.HandleAsync(new GetEventDetailQuery(priced.Id), CancellationToken.None);
        Assert.Equal(25000, pricedResult!.PriceKopecks);

        var freeResult = await handler.HandleAsync(new GetEventDetailQuery(free.Id), CancellationToken.None);
        Assert.Null(freeResult!.PriceKopecks);
    }

    // #2247 — the slot's description flows through to the DTO so EventDetail can render it; null when unset.
    [Fact]
    public async Task SurfacesDescription_FromSlot()
    {
        var described = ScheduleSlot.Create(Studio, "Blurbed Class", new TimeRange(Start, End), 10, "Hatha", Space, instructorId: null, description: "A gentle morning practice.");
        var undescribed = ScheduleSlot.Create(Studio, "No Blurb", new TimeRange(Start, End), 10, "Hatha", Space);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(described, CancellationToken.None);
        await slots.AddAsync(undescribed, CancellationToken.None);

        var handler = new GetEventDetailHandler(slots, new FakeStudioInstructorRepository(), new FakeHallRepository());

        var describedResult = await handler.HandleAsync(new GetEventDetailQuery(described.Id), CancellationToken.None);
        Assert.Equal("A gentle morning practice.", describedResult!.Description);

        var undescribedResult = await handler.HandleAsync(new GetEventDetailQuery(undescribed.Id), CancellationToken.None);
        Assert.Null(undescribedResult!.Description);
    }

    // #2095 — the slot's cover image flows through to the DTO so EventDetail's hero can render it;
    // null when unset (the hero renders its empty state).
    [Fact]
    public async Task SurfacesCoverImageUrl_FromSlot()
    {
        var covered = ScheduleSlot.Create(Studio, "Cover Class", new TimeRange(Start, End), 10, "Hatha", Space, instructorId: null, coverImageUrl: "/media/cover.jpg");
        var uncovered = ScheduleSlot.Create(Studio, "No Cover", new TimeRange(Start, End), 10, "Hatha", Space);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(covered, CancellationToken.None);
        await slots.AddAsync(uncovered, CancellationToken.None);

        var handler = new GetEventDetailHandler(slots, new FakeStudioInstructorRepository(), new FakeHallRepository());

        var coveredResult = await handler.HandleAsync(new GetEventDetailQuery(covered.Id), CancellationToken.None);
        Assert.Equal("/media/cover.jpg", coveredResult!.CoverImageUrl);

        var uncoveredResult = await handler.HandleAsync(new GetEventDetailQuery(uncovered.Id), CancellationToken.None);
        Assert.Null(uncoveredResult!.CoverImageUrl);
    }

    [Fact]
    public async Task ReturnsNull_WhenSlotMissing()
    {
        var handler = new GetEventDetailHandler(new FakeScheduleSlotRepository(), new FakeStudioInstructorRepository(), new FakeHallRepository());
        var result = await handler.HandleAsync(new GetEventDetailQuery(ScheduleSlotId.New()), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task ReturnsEmptyInstructor_WhenSlotHasNone()
    {
        var slot = ScheduleSlot.Create(Studio, "Open Practice", new TimeRange(Start, End), 10, "Hatha", Space);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);

        var handler = new GetEventDetailHandler(slots, new FakeStudioInstructorRepository(), new FakeHallRepository());
        var result = await handler.HandleAsync(new GetEventDetailQuery(slot.Id), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(string.Empty, result!.InstructorDisplayName);
    }

    // #2096 → #2534 — the hall (зал) is resolved from the slot's HallId. Every slot now has a hall
    // (#2534: SPACE is required), so "no hall on the slot" is no longer a reachable state — the only
    // remaining null-name path is the hall row itself being gone from the repository (deleted after the
    // slot was created). Repurposed from the old "slot has no hall" case to that still-real path;
    // reported per task instructions rather than silently forcing the old (now-impossible) scenario.
    [Fact]
    public async Task ResolvesHallName_FromSlotHallId()
    {
        var hall = Hall.Create(Studio, "Зал «Сакура»", 14);
        var withHall = ScheduleSlot.Create(Studio, "In a Hall", new TimeRange(Start, End), 10, "Hatha", instructorId: null, hallId: hall.Id);
        var missingHallRow = ScheduleSlot.Create(Studio, "Hall Row Gone", new TimeRange(Start, End), 10, "Hatha", HallId.New());

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(withHall, CancellationToken.None);
        await slots.AddAsync(missingHallRow, CancellationToken.None);
        var halls = new FakeHallRepository();
        await halls.AddAsync(hall, CancellationToken.None);

        var handler = new GetEventDetailHandler(slots, new FakeStudioInstructorRepository(), halls);

        var hallResult = await handler.HandleAsync(new GetEventDetailQuery(withHall.Id), CancellationToken.None);
        Assert.Equal("Зал «Сакура»", hallResult!.HallName);

        var missingHallResult = await handler.HandleAsync(new GetEventDetailQuery(missingHallRow.Id), CancellationToken.None);
        Assert.Null(missingHallResult!.HallName);
    }
}

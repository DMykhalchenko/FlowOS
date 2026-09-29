using FlowOS.BuildingBlocks.Domain.Platform;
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
        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Morning Hatha", new TimeRange(Start, End), 8, "Hatha", Space, instructor.Id);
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

    // #2719 — an ACTOR is a person (ADR-0016), and a StudioInstructor row is not one. This projected
    // slot.InstructorId into the field named InstructorActorId, so it compared unequal to every real
    // actor: the teacher was offered «Записатися» on the class they were teaching, and the attendance
    // roster recorded their part — and the trust signal sealed from it — against a subject that is not
    // a human. The name was asserted here from the beginning; the id was asserted by nobody, which is
    // exactly how the sibling query (GetPublicOpenSlotsHandler, which has both of these tests) stayed
    // right while this one drifted.
    [Fact]
    public async Task ProjectsInstructorActorId_FromLinkedActor_NotTheInstructorRowId()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(Studio, "Olena");
        instructor.LinkActor(actorId);

        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Morning Hatha", new TimeRange(Start, End), 8, "Hatha", Space, instructor.Id);
        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetEventDetailHandler(slots, instructors, new FakeHallRepository());
        var result = await handler.HandleAsync(new GetEventDetailQuery(slot.Id), CancellationToken.None);

        Assert.Equal(actorId.Value, result!.InstructorActorId);
        Assert.NotEqual(instructor.Id.Value, result.InstructorActorId);
    }

    // No linked identity (DEC-032) means no trust subject, and null is the honest answer: a roster row
    // keyed by the instructor row id fabricated a subject that no person could ever match.
    [Fact]
    public async Task InstructorActorId_IsNull_WhenInstructorNotLinked()
    {
        var instructor = StudioInstructor.Create(Studio, "Staff");
        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Open Mat", new TimeRange(Start, End), 8, "Hatha", Space, instructor.Id);
        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetEventDetailHandler(slots, instructors, new FakeHallRepository());
        var result = await handler.HandleAsync(new GetEventDetailQuery(slot.Id), CancellationToken.None);

        Assert.Equal("Staff", result!.InstructorDisplayName);
        Assert.Null(result.InstructorActorId);
    }

    // #2245 — the slot's price flows through to the DTO so EventDetail can render it; null when unset.
    [Fact]
    public async Task SurfacesPriceKopecks_FromSlot()
    {
        var priced = ScheduleSlot.CreateHistoricalFixture(Studio, "Paid Class", new TimeRange(Start, End), 10, "Hatha", Space, instructorId: null, priceKopecks: 25000);
        var free = ScheduleSlot.CreateHistoricalFixture(Studio, "No Price", new TimeRange(Start, End), 10, "Hatha", Space);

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
        var described = ScheduleSlot.CreateHistoricalFixture(Studio, "Blurbed Class", new TimeRange(Start, End), 10, "Hatha", Space, instructorId: null, description: "A gentle morning practice.");
        var undescribed = ScheduleSlot.CreateHistoricalFixture(Studio, "No Blurb", new TimeRange(Start, End), 10, "Hatha", Space);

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
        var covered = ScheduleSlot.CreateHistoricalFixture(Studio, "Cover Class", new TimeRange(Start, End), 10, "Hatha", Space, instructorId: null, coverImageUrl: "/media/cover.jpg");
        var uncovered = ScheduleSlot.CreateHistoricalFixture(Studio, "No Cover", new TimeRange(Start, End), 10, "Hatha", Space);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(covered, CancellationToken.None);
        await slots.AddAsync(uncovered, CancellationToken.None);

        var handler = new GetEventDetailHandler(slots, new FakeStudioInstructorRepository(), new FakeHallRepository());

        var coveredResult = await handler.HandleAsync(new GetEventDetailQuery(covered.Id), CancellationToken.None);
        Assert.Equal("/media/cover.jpg", coveredResult!.CoverImageUrl);

        var uncoveredResult = await handler.HandleAsync(new GetEventDetailQuery(uncovered.Id), CancellationToken.None);
        Assert.Null(uncoveredResult!.CoverImageUrl);
    }

    // #6613 — the typed address a venue-less slot was created with never reached the detail read, so the
    // public booking page could not tell a participant where to go.
    [Fact]
    public async Task SurfacesLocation_FromSlot()
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Park class", new TimeRange(Start, End), 8, "Hatha", null, location: "Kyiv, Shevchenka Park");
        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);

        var handler = new GetEventDetailHandler(slots, new FakeStudioInstructorRepository(), new FakeHallRepository());
        var result = await handler.HandleAsync(new GetEventDetailQuery(slot.Id), CancellationToken.None);

        Assert.Equal("Kyiv, Shevchenka Park", result!.Location);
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
        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Open Practice", new TimeRange(Start, End), 10, "Hatha", Space);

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
        var withHall = ScheduleSlot.CreateHistoricalFixture(Studio, "In a Hall", new TimeRange(Start, End), 10, "Hatha", instructorId: null, hallId: hall.Id);
        var missingHallRow = ScheduleSlot.CreateHistoricalFixture(Studio, "Hall Row Gone", new TimeRange(Start, End), 10, "Hatha", HallId.New());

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

    // #3304 — the hall's photo travels BESIDE the slot's own cover, never merged into it. The detail
    // surface folds the two at render time (CoverImageUrl ?? HallPhotoUrl); this query must not, because
    // the create/edit form reads "no cover chosen" from CoverImageUrl and saves whatever it finds there.
    // A folded query would make the first edit of any class persist the room's photo onto the slot, after
    // which re-photographing the hall would strand every earlier event on a stale copy.
    [Fact]
    public async Task CarriesHallPhoto_SeparatelyFromTheSlotsOwnCover()
    {
        var hall = Hall.Create(Studio, "Зал «Сакура»", 14, photoUrl: "/media/halls/sakura.jpg");

        var noCover = ScheduleSlot.CreateHistoricalFixture(Studio, "No Cover", new TimeRange(Start, End), 10, "Hatha", instructorId: null, hallId: hall.Id);
        var ownCover = ScheduleSlot.CreateHistoricalFixture(Studio, "Own Cover", new TimeRange(Start, End), 10, "Hatha", instructorId: null, hallId: hall.Id);
        ownCover.SetCoverImage("/media/slots/own.jpg");

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(noCover, CancellationToken.None);
        await slots.AddAsync(ownCover, CancellationToken.None);
        var halls = new FakeHallRepository();
        await halls.AddAsync(hall, CancellationToken.None);

        var handler = new GetEventDetailHandler(slots, new FakeStudioInstructorRepository(), halls);

        var without = await handler.HandleAsync(new GetEventDetailQuery(noCover.Id), CancellationToken.None);
        Assert.Null(without!.CoverImageUrl);
        Assert.Equal("/media/halls/sakura.jpg", without.HallPhotoUrl);

        // The control: a slot WITH its own cover still reports the hall's photo, unchanged and unmerged.
        // Without this case the assertion above would also pass on a query that overwrote CoverImageUrl.
        var with = await handler.HandleAsync(new GetEventDetailQuery(ownCover.Id), CancellationToken.None);
        Assert.Equal("/media/slots/own.jpg", with!.CoverImageUrl);
        Assert.Equal("/media/halls/sakura.jpg", with.HallPhotoUrl);
    }
}

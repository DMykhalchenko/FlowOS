// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class GetSlotHostDetailHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Start = new(2025, 6, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddHours(1);

    [Fact]
    public async Task ReturnsNull_WhenSlotMissing()
    {
        var handler = new GetSlotHostDetailHandler(
            new FakeScheduleSlotRepository(), new FakeHallRepository(), new FakeStudioInstructorRepository());

        var result = await handler.HandleAsync(new GetSlotHostDetailQuery(Studio, ScheduleSlotId.New()), CancellationToken.None);

        Assert.Null(result);
    }

    // #5233's whole reason to exist: a host managing a class they have not opened for booking yet must
    // still see it. ScheduleSlot.CreateHistoricalFixture defaults to Draft (no .OpenBooking() call) —
    // exactly the state SlotDetail's own header comment claims a sibling query cannot resolve.
    [Fact]
    public async Task Resolves_DraftSlot_JustLikeAnyOtherStatus()
    {
        var hall = Hall.Create(Studio, "Зал «Сакура»", 14, photoUrl: "/media/halls/sakura.jpg");
        var instructor = StudioInstructor.Create(Studio, "Olena");
        var draft = ScheduleSlot.CreateHistoricalFixture(
            Studio, "Draft Class", new TimeRange(Start, End), 10, "Hatha", hall.Id, instructor.Id, priceKopecks: 25000);
        Assert.Equal(nameof(ScheduleSlotStatus.Draft), draft.Status.ToString());

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(draft, CancellationToken.None);
        var halls = new FakeHallRepository();
        await halls.AddAsync(hall, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetSlotHostDetailHandler(slots, halls, instructors);
        var result = await handler.HandleAsync(new GetSlotHostDetailQuery(Studio, draft.Id), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("Olena", result!.InstructorDisplayName);
        Assert.Equal("Зал «Сакура»", result.HallName);
        Assert.Equal(25000, result.PriceKopecks);
    }

    [Fact]
    public async Task ResolvesInstructorAndHallNames_WhenBothAssigned()
    {
        var hall = Hall.Create(Studio, "Студія А", 20);
        var instructor = StudioInstructor.Create(Studio, "Danylo");
        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Vinyasa", new TimeRange(Start, End), 16, "Vinyasa", hall.Id, instructor.Id);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);
        var halls = new FakeHallRepository();
        await halls.AddAsync(hall, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetSlotHostDetailHandler(slots, halls, instructors);
        var result = await handler.HandleAsync(new GetSlotHostDetailQuery(Studio, slot.Id), CancellationToken.None);

        Assert.Equal("Danylo", result!.InstructorDisplayName);
        Assert.Equal("Студія А", result.HallName);
    }

    [Fact]
    public async Task LeavesInstructorAndHallNull_WhenNeitherAssigned()
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Open Practice", new TimeRange(Start, End), 10, "Hatha", hallId: null);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);

        var handler = new GetSlotHostDetailHandler(slots, new FakeHallRepository(), new FakeStudioInstructorRepository());
        var result = await handler.HandleAsync(new GetSlotHostDetailQuery(Studio, slot.Id), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Null(result!.InstructorDisplayName);
        Assert.Null(result.HallName);
        Assert.Null(result.HallPhotoUrl);
    }

    [Fact]
    public async Task ResolvesOnlyTheAssignedOne_WhenOnlyHallIsSet()
    {
        var hall = Hall.Create(Studio, "Зал Б", 12);
        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "No Teacher Yet", new TimeRange(Start, End), 12, "Hatha", hall.Id);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);
        var halls = new FakeHallRepository();
        await halls.AddAsync(hall, CancellationToken.None);

        var handler = new GetSlotHostDetailHandler(slots, halls, new FakeStudioInstructorRepository());
        var result = await handler.HandleAsync(new GetSlotHostDetailQuery(Studio, slot.Id), CancellationToken.None);

        Assert.Null(result!.InstructorDisplayName);
        Assert.Equal("Зал Б", result.HallName);
    }

    // #3304 — same hero-image fallback rule EventDetail's own HeroImageUrl uses: the slot's own cover
    // wins when set, the hall's photo is the fallback, and neither present means genuinely no image.
    [Theory]
    [InlineData("/media/slots/own.jpg", "/media/halls/sakura.jpg", "/media/slots/own.jpg")]
    [InlineData(null, "/media/halls/sakura.jpg", "/media/halls/sakura.jpg")]
    [InlineData(null, null, null)]
    public async Task HeroImageUrl_PrefersCover_ThenHallPhoto_ThenNull(string? cover, string? hallPhoto, string? expected)
    {
        var hall = Hall.Create(Studio, "Зал «Сакура»", 14, photoUrl: hallPhoto);
        var slot = ScheduleSlot.CreateHistoricalFixture(
            Studio, "Fixture", new TimeRange(Start, End), 10, "Hatha", hall.Id, coverImageUrl: cover);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);
        var halls = new FakeHallRepository();
        await halls.AddAsync(hall, CancellationToken.None);

        var handler = new GetSlotHostDetailHandler(slots, halls, new FakeStudioInstructorRepository());
        var result = await handler.HandleAsync(new GetSlotHostDetailQuery(Studio, slot.Id), CancellationToken.None);

        Assert.Equal(expected, result!.HeroImageUrl);
    }
}

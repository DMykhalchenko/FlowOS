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

    [Fact]
    public async Task ReturnsDetail_WithInstructorName_ResolvedCrossTenant()
    {
        var instructor = StudioInstructor.Create(Studio, "Olena");
        var slot = ScheduleSlot.Create(Studio, "Morning Hatha", new TimeRange(Start, End), 8, instructor.Id);
        slot.OpenBooking();

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);
        var instructors = new FakeStudioInstructorRepository();
        await instructors.AddAsync(instructor, CancellationToken.None);

        var handler = new GetEventDetailHandler(slots, instructors);
        var result = await handler.HandleAsync(new GetEventDetailQuery(slot.Id), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(slot.Id.Value, result!.SlotId);
        Assert.Equal("Morning Hatha", result.Title);
        Assert.Equal("Olena", result.InstructorDisplayName);
        Assert.Equal(Studio.Value, result.TenantId);
        Assert.Equal(8, result.Capacity);
        Assert.Equal("BookingOpen", result.Status);
    }

    [Fact]
    public async Task ReturnsNull_WhenSlotMissing()
    {
        var handler = new GetEventDetailHandler(new FakeScheduleSlotRepository(), new FakeStudioInstructorRepository());
        var result = await handler.HandleAsync(new GetEventDetailQuery(ScheduleSlotId.New()), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task ReturnsEmptyInstructor_WhenSlotHasNone()
    {
        var slot = ScheduleSlot.Create(Studio, "Open Practice", new TimeRange(Start, End), 10, null);

        var slots = new FakeScheduleSlotRepository();
        await slots.AddAsync(slot, CancellationToken.None);

        var handler = new GetEventDetailHandler(slots, new FakeStudioInstructorRepository());
        var result = await handler.HandleAsync(new GetEventDetailQuery(slot.Id), CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(string.Empty, result!.InstructorDisplayName);
    }
}

using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class GetClassAvailabilityQueryTests
{
    private static readonly TenantId Tenant = TenantId.New();

    // #2534 — every class has a space, so the handler resolves the studio's default one when the command
    // names none. A studio with no space is a state the app cannot be in (one is created with the studio),
    // so a fake with an empty hall repository is not a leaner test — it is an impossible one.
    private static async Task<FakeHallRepository> SeededSpaceAsync(TenantId tenant)
    {
        var halls = new FakeHallRepository();
        await halls.AddAsync(Hall.Create(tenant, "Простір студії", 100), CancellationToken.None);
        return halls;
    }
    // #3351 — these slots go through the real CreateScheduleSlotHandler, which now refuses a past start;
    // a literal DateTimeOffset.UtcNow captured here is already past by the time the guard runs.
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow.AddMinutes(5);
    private static readonly DateTimeOffset Later = Now.AddHours(1);

    [Fact]
    public async Task ReturnsCorrectRemainingCapacity()
    {
        var repo = new FakeScheduleSlotRepository();
        var createHandler = new CreateScheduleSlotHandler(repo, await SeededSpaceAsync(Tenant), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());
        var dto = await createHandler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "Morning Flow", Now, Later, 10, "Hatha"), CancellationToken.None);

        var handler = new GetClassAvailabilityQueryHandler(repo);
        var availability = await handler.HandleAsync(
            new GetClassAvailabilityQuery(Tenant, new FlowOS.Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId(dto.Id)),
            _ => Task.FromResult(3),
            CancellationToken.None);

        Assert.NotNull(availability);
        Assert.Equal(10, availability.Capacity);
        Assert.Equal(3, availability.BookedCount);
        Assert.True(availability.IsOpen);
    }

    [Fact]
    public async Task ReturnsNotOpen_WhenAtCapacity()
    {
        var repo = new FakeScheduleSlotRepository();
        var createHandler = new CreateScheduleSlotHandler(repo, await SeededSpaceAsync(Tenant), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());
        var dto = await createHandler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "Morning Flow", Now, Later, 5, "Hatha"), CancellationToken.None);

        var handler = new GetClassAvailabilityQueryHandler(repo);
        var availability = await handler.HandleAsync(
            new GetClassAvailabilityQuery(Tenant, new FlowOS.Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId(dto.Id)),
            _ => Task.FromResult(5),
            CancellationToken.None);

        Assert.NotNull(availability);
        Assert.False(availability.IsOpen);
    }

    [Fact]
    public async Task ReportsTheSlotStatus_SoACancelledClassIsNotMistakenForABookableOne()
    {
        var repo = new FakeScheduleSlotRepository();
        var createHandler = new CreateScheduleSlotHandler(repo, await SeededSpaceAsync(Tenant), new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());
        var dto = await createHandler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, "Morning Flow", Now, Later, 10, "Hatha"), CancellationToken.None);
        var slotId = new FlowOS.Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId(dto.Id);
        var handler = new GetClassAvailabilityQueryHandler(repo);

        var before = await handler.HandleAsync(new GetClassAvailabilityQuery(Tenant, slotId), _ => Task.FromResult(0), CancellationToken.None);
        var slot = await repo.FindAsync(slotId, Tenant, CancellationToken.None);
        slot!.Cancel("host_cancelled", Now.AddMinutes(-1));
        var after = await handler.HandleAsync(new GetClassAvailabilityQuery(Tenant, slotId), _ => Task.FromResult(0), CancellationToken.None);

        Assert.True(before!.SlotStatusIsBookingOpen);
        Assert.False(after!.SlotStatusIsBookingOpen);
    }

    [Fact]
    public async Task ReturnsNull_WhenSlotNotFound()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new GetClassAvailabilityQueryHandler(repo);

        var availability = await handler.HandleAsync(
            new GetClassAvailabilityQuery(Tenant, FlowOS.Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId.New()),
            _ => Task.FromResult(0),
            CancellationToken.None);

        Assert.Null(availability);
    }
}

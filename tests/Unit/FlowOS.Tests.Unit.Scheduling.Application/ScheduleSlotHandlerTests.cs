using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class ScheduleSlotHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly DateTimeOffset Later = Now.AddHours(1);
    private const string DefaultTitle = "Morning Flow";

    // ── CreateScheduleSlotHandler ─────────────────────────────────────────

    [Fact]
    public async Task CreateSlot_ValidInput_PersistsAndReturnsDto()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, new FakeHallRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10), CancellationToken.None);

        Assert.NotEqual(Guid.Empty, dto.Id);
        Assert.Equal("Draft", dto.Status);
        Assert.Equal(10, dto.Capacity);
        Assert.Equal(DefaultTitle, dto.Title);
    }

    [Fact]
    public async Task CreateSlot_InvalidTimeRange_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, new FakeHallRepository());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateScheduleSlotCommand(Tenant, DefaultTitle, Later, Now, 10), CancellationToken.None));
    }

    [Fact]
    public async Task CreateSlot_ZeroCapacity_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, new FakeHallRepository());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 0), CancellationToken.None));
    }

    [Fact]
    public async Task CreateSlot_WithDiscipline_PersistsDisciplineSlug()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, new FakeHallRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10, Discipline: "Ashtanga Mysore"),
            CancellationToken.None);

        var stored = await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal("Ashtanga Mysore", stored.Discipline);
    }

    [Fact]
    public async Task CreateSlot_WithoutDiscipline_PersistsNull()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, new FakeHallRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10), CancellationToken.None);

        var stored = await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Null(stored.Discipline);
    }

    [Fact]
    public async Task CreateSlot_WithPrice_PersistsKopecks()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, new FakeHallRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10, PriceKopecks: 25000),
            CancellationToken.None);

        var stored = await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal(25000, stored.PriceKopecks);
    }

    [Fact]
    public async Task CreateSlot_WithoutPrice_PersistsNull()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, new FakeHallRepository());

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 10), CancellationToken.None);

        var stored = await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Null(stored.PriceKopecks);
    }

    [Fact]
    public async Task CreateSlot_WithHall_CapacityWithinHall_PersistsHallId()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);
        var handler = new CreateScheduleSlotHandler(repo, halls);

        var dto = await handler.HandleAsync(
            new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 15, HallId: hall.Id),
            CancellationToken.None);

        var stored = await repo.FindByIdAsync(new ScheduleSlotId(dto.Id), CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal(hall.Id, stored.HallId);
        Assert.Equal(15, dto.Capacity);
    }

    [Fact]
    public async Task CreateSlot_WithHall_CapacityExceedsHall_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 10);
        await halls.AddAsync(hall, CancellationToken.None);
        var handler = new CreateScheduleSlotHandler(repo, halls);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 11, HallId: hall.Id),
                CancellationToken.None));

        Assert.Equal("schedule.slot_capacity_exceeds_hall", ex.Message);
    }

    [Fact]
    public async Task CreateSlot_WithUnknownHall_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new CreateScheduleSlotHandler(repo, new FakeHallRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateScheduleSlotCommand(Tenant, DefaultTitle, Now, Later, 5, HallId: HallId.New()),
                CancellationToken.None));

        Assert.Equal("schedule.hall_not_found", ex.Message);
    }

    // ── OpenSlotForBookingHandler ─────────────────────────────────────────

    [Fact]
    public async Task OpenSlot_ExistingDraftSlot_TransitionsToBookingOpen()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now, Later), 5);
        await repo.AddAsync(slot, CancellationToken.None);

        var handler = new OpenSlotForBookingHandler(repo);
        var dto = await handler.HandleAsync(
            new OpenSlotForBookingCommand(Tenant, slot.Id), CancellationToken.None);

        Assert.Equal("BookingOpen", dto.Status);
    }

    [Fact]
    public async Task OpenSlot_NotFound_Throws()
    {
        var repo = new FakeScheduleSlotRepository();
        var handler = new OpenSlotForBookingHandler(repo);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new OpenSlotForBookingCommand(Tenant, FlowOS.Modules.Scheduling.Domain.ValueObjects.ScheduleSlotId.New()),
                CancellationToken.None));
    }

    [Fact]
    public async Task OpenSlot_WrongTenant_NotFound()
    {
        var otherTenant = TenantId.New();
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now, Later), 5);
        await repo.AddAsync(slot, CancellationToken.None);

        var handler = new OpenSlotForBookingHandler(repo);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new OpenSlotForBookingCommand(otherTenant, slot.Id), CancellationToken.None));
    }

    // ── CancelSlotHandler ────────────────────────────────────────────────

    [Fact]
    public async Task CancelSlot_ExistingSlot_TransitionsToCancelled()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(Tenant, DefaultTitle, new(Now, Later), 5);
        await repo.AddAsync(slot, CancellationToken.None);

        var handler = new CancelSlotHandler(repo);
        var dto = await handler.HandleAsync(
            new CancelSlotCommand(Tenant, slot.Id, "weather"), CancellationToken.None);

        Assert.Equal("Cancelled", dto.Status);
    }

    // ── GetTenantScheduleQueryHandler ────────────────────────────────────

    [Fact]
    public async Task GetTenantSchedule_ReturnsTenantScopedSlots()
    {
        var otherTenant = TenantId.New();
        var repo = new FakeScheduleSlotRepository();
        await repo.AddAsync(ScheduleSlot.Create(Tenant, DefaultTitle, new(Now, Later), 3), CancellationToken.None);
        await repo.AddAsync(ScheduleSlot.Create(Tenant, DefaultTitle, new(Now.AddHours(2), Later.AddHours(2)), 4), CancellationToken.None);
        await repo.AddAsync(ScheduleSlot.Create(otherTenant, DefaultTitle, new(Now, Later), 2), CancellationToken.None);

        var handler = new GetTenantScheduleQueryHandler(repo);
        var result = await handler.HandleAsync(new GetTenantScheduleQuery(Tenant, FlowOS.BuildingBlocks.Application.Pagination.PageRequest.Of(1, 100)), CancellationToken.None);

        Assert.Equal(2, result.Items.Count);
        Assert.All(result.Items, dto => Assert.Equal("Draft", dto.Status));
    }
}

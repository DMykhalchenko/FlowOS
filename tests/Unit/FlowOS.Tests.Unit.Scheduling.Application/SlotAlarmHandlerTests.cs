using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7347 — entering and leaving an alarm through the handlers: the tenant scopes the lookup.
public sealed class SlotAlarmHandlerTests
{
    private static readonly DateTimeOffset Now = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Studio = TenantId.New();

    private static async Task<(FakeScheduleSlotRepository Repo, ScheduleSlot Slot)> OpenClassAsync()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(Studio, "Yoga", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 8, "Hatha", HallId.New());
        slot.OpenBooking();
        await repo.AddAsync(slot, CancellationToken.None);
        return (repo, slot);
    }

    [Fact]
    public async Task EnterThenEnd_RoundTripsThroughTheDto()
    {
        var (repo, slot) = await OpenClassAsync();

        var held = await new EnterSlotAlarmHandler(repo).HandleAsync(new EnterSlotAlarmCommand(Studio, slot.Id), CancellationToken.None);
        Assert.Equal("Alarm", held.Status);

        var open = await new EndSlotAlarmHandler(repo).HandleAsync(new EndSlotAlarmCommand(Studio, slot.Id), CancellationToken.None);
        Assert.Equal("BookingOpen", open.Status);
    }

    [Fact]
    public async Task Enter_OtherTenantsSlot_IsNotFound_AndTheClassIsUntouched()
    {
        var (repo, slot) = await OpenClassAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new EnterSlotAlarmHandler(repo).HandleAsync(new EnterSlotAlarmCommand(TenantId.New(), slot.Id), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    [Fact]
    public async Task End_OtherTenantsSlot_IsNotFound_AndTheAlarmStays()
    {
        var (repo, slot) = await OpenClassAsync();
        await new EnterSlotAlarmHandler(repo).HandleAsync(new EnterSlotAlarmCommand(Studio, slot.Id), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new EndSlotAlarmHandler(repo).HandleAsync(new EndSlotAlarmCommand(TenantId.New(), slot.Id), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Equal(ScheduleSlotStatus.Alarm, slot.Status);
    }

    private static async Task<(FakeScheduleSlotRepository Repo, ScheduleSlot Slot)> OpenStudioLessClassAsync()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(null, "Практика", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 8, "Hatha", null, ownedBy: SlotOwner.Practitioner(PlatformActorId.New()));
        slot.OpenBooking();
        await repo.AddAsync(slot, CancellationToken.None);
        return (repo, slot);
    }

    [Fact]
    public async Task AClassWithNoStudio_EntersAndEndsAnAlarm_ByANullTenant()
    {
        var (repo, slot) = await OpenStudioLessClassAsync();

        var held = await new EnterSlotAlarmHandler(repo).HandleAsync(new EnterSlotAlarmCommand(null, slot.Id), CancellationToken.None);
        Assert.Equal("Alarm", held.Status);

        var open = await new EndSlotAlarmHandler(repo).HandleAsync(new EndSlotAlarmCommand(null, slot.Id), CancellationToken.None);
        Assert.Equal("BookingOpen", open.Status);
    }

    [Fact]
    public async Task ANullTenant_NeverReachesAStudiosClass()
    {
        var (repo, slot) = await OpenClassAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new EnterSlotAlarmHandler(repo).HandleAsync(new EnterSlotAlarmCommand(null, slot.Id), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    [Fact]
    public async Task AStudiosTenant_NeverReachesAClassWithNoStudio()
    {
        var (repo, slot) = await OpenStudioLessClassAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new EnterSlotAlarmHandler(repo).HandleAsync(new EnterSlotAlarmCommand(Studio, slot.Id), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }
}

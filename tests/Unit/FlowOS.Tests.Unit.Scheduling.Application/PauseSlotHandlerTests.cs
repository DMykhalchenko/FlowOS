using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7309 — pausing and resuming through the handlers: the tenant scopes the lookup, and a venue-less slot answers only its practitioner owner.
public sealed class PauseSlotHandlerTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly TenantId Studio = TenantId.New();

    private static async Task<(FakeScheduleSlotRepository Repo, ScheduleSlot Slot)> OpenClassAsync(TenantId? tenant = null, PlatformActorId? owner = null)
    {
        var repo = new FakeScheduleSlotRepository();
        var range = new TimeRange(Now.AddHours(1), Now.AddHours(2));
        var slot = tenant is { } t
            ? ScheduleSlot.Create(t, "Yoga", range, 8, "Hatha", HallId.New())
            : ScheduleSlot.Create(null, "Yoga", range, 8, "Hatha", null, location: "Park", ownedBy: SlotOwner.Practitioner(owner!.Value));
        slot.OpenBooking();
        await repo.AddAsync(slot, CancellationToken.None);
        return (repo, slot);
    }

    [Fact]
    public async Task Pause_ThenResume_RoundTripsThroughTheDto()
    {
        var (repo, slot) = await OpenClassAsync(Studio);

        var paused = await new PauseSlotHandler(repo).HandleAsync(new PauseSlotCommand(Studio, slot.Id, Now.AddHours(1)), CancellationToken.None);
        Assert.Equal("Paused", paused.Status);
        Assert.NotNull(paused.ResumeAtUtc);

        var resumed = await new ResumeSlotHandler(repo).HandleAsync(new ResumeSlotCommand(Studio, slot.Id), CancellationToken.None);
        Assert.Equal("BookingOpen", resumed.Status);
        Assert.Null(resumed.ResumeAtUtc);
    }

    [Fact]
    public async Task Pause_OtherTenantsSlot_IsNotFound()
    {
        var (repo, slot) = await OpenClassAsync(Studio);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new PauseSlotHandler(repo).HandleAsync(new PauseSlotCommand(TenantId.New(), slot.Id, Now.AddHours(1)), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    [Fact]
    public async Task Resume_OtherTenantsSlot_IsNotFound()
    {
        var (repo, slot) = await OpenClassAsync(Studio);
        await new PauseSlotHandler(repo).HandleAsync(new PauseSlotCommand(Studio, slot.Id, Now.AddHours(1)), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ResumeSlotHandler(repo).HandleAsync(new ResumeSlotCommand(TenantId.New(), slot.Id), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Equal(ScheduleSlotStatus.Paused, slot.Status);
    }

    [Fact]
    public async Task Pause_VenuelessSlot_OnlyItsPractitionerOwnerMay()
    {
        var owner = PlatformActorId.New();
        var (repo, slot) = await OpenClassAsync(owner: owner);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new PauseSlotHandler(repo).HandleAsync(new PauseSlotCommand(null, slot.Id, Now.AddHours(1), PlatformActorId.New()), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new PauseSlotHandler(repo).HandleAsync(new PauseSlotCommand(null, slot.Id, Now.AddHours(1)), CancellationToken.None));
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);

        var dto = await new PauseSlotHandler(repo).HandleAsync(new PauseSlotCommand(null, slot.Id, Now.AddHours(1), owner), CancellationToken.None);
        Assert.Equal("Paused", dto.Status);
    }
}

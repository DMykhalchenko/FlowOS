using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// INV-SCH-020 (#8950, layer 2) — setting the place of an existing class with no studio: only its practitioner owner, and the same answer for «no such class» and «not yours».
public sealed class SetSlotPlaceHandlerTests
{
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly DateTimeOffset Today = new(2099, 1, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeRange Range = new(Today.AddDays(5), Today.AddDays(5).AddHours(1));

    private static async Task<(FakeScheduleSlotRepository Repo, ScheduleSlot Slot)> DraftAsync()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.CreateDraft(null, "Pop-up", SlotOwner.Practitioner(Teacher), Range, 8, "Hatha");
        await repo.AddAsync(slot, CancellationToken.None);
        return (repo, slot);
    }

    [Fact]
    public async Task TheOwner_GivesADraftItsPlace()
    {
        var (repo, slot) = await DraftAsync();

        var dto = await new SetSlotPlaceHandler(repo).HandleAsync(new SetSlotPlaceCommand(slot.Id, Teacher, "Park Shevchenko"), CancellationToken.None);

        Assert.Equal(slot.Id.Value, dto.Id);
        Assert.Equal("Park Shevchenko", slot.Location);
    }

    [Fact]
    public async Task SomeoneElse_GetsTheAnswerOfNoSuchClass_AndNothingChanges()
    {
        var (repo, slot) = await DraftAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SetSlotPlaceHandler(repo).HandleAsync(new SetSlotPlaceCommand(slot.Id, PlatformActorId.New(), "Park"), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Null(slot.Location);
    }

    [Fact]
    public async Task AStudiosClass_IsNotAPractitionersToSet()
    {
        var repo = new FakeScheduleSlotRepository();
        var studios = ScheduleSlot.Create(TenantId.New(), "Morning Yoga", Range, 10, "Hatha", null);
        await repo.AddAsync(studios, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SetSlotPlaceHandler(repo).HandleAsync(new SetSlotPlaceCommand(studios.Id, Teacher, "Park"), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
    }

    [Fact]
    public async Task APractitionersClassInAStudiosHall_RefusesIt_TheStudioIsItsVenue()
    {
        var (repo, slot) = await DraftAsync();
        slot.PlaceInLeasedHall(TenantId.New(), HallId.New());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SetSlotPlaceHandler(repo).HandleAsync(new SetSlotPlaceCommand(slot.Id, Teacher, "Park"), CancellationToken.None));

        Assert.Equal("schedule.slot_has_a_venue", ex.Message);
    }

    [Fact]
    public async Task NoPlaceAtAll_IsRefused()
    {
        var (repo, slot) = await DraftAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SetSlotPlaceHandler(repo).HandleAsync(new SetSlotPlaceCommand(slot.Id, Teacher), CancellationToken.None));

        Assert.Equal("schedule.place_required", ex.Message);
    }
}

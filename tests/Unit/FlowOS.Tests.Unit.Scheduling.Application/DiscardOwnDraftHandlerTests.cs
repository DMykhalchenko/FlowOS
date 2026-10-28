// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7431 — the step back of a publish that broke halfway removes the teacher's own never-opened draft and nothing else: not another person's, not an opened class, not a studio's.
public sealed class DiscardOwnDraftHandlerTests
{
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private static async Task<(FakeScheduleSlotRepository Repo, ScheduleSlot Slot)> OwnDraftAsync()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.CreateDraft(null, "Моя практика", SlotOwner.Practitioner(Teacher));
        await repo.AddAsync(slot, CancellationToken.None);
        return (repo, slot);
    }

    [Fact]
    public async Task TheTeachersOwnNeverOpenedDraft_IsRemoved()
    {
        var (repo, slot) = await OwnDraftAsync();

        await new DiscardOwnDraftHandler(repo).HandleAsync(new DiscardOwnDraftCommand(slot.Id, Teacher), CancellationToken.None);

        Assert.Null(await repo.FindByIdAsync(slot.Id, CancellationToken.None));
    }

    [Fact]
    public async Task SomeoneElsesDraft_ReadsAsNotFound_AndStays()
    {
        var (repo, slot) = await OwnDraftAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new DiscardOwnDraftHandler(repo).HandleAsync(new DiscardOwnDraftCommand(slot.Id, PlatformActorId.New()), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.NotNull(await repo.FindByIdAsync(slot.Id, CancellationToken.None));
    }

    // A class that was opened — anyone may have been told of it — is cancelled, never deleted.
    [Fact]
    public async Task AnOpenedClass_IsNeverRemoved()
    {
        var repo = new FakeScheduleSlotRepository();
        var start = DateTimeOffset.UtcNow.AddDays(3);
        var slot = ScheduleSlot.Create(null, "Відкрите", new TimeRange(start, start.AddHours(1)), 10, "Hatha", null, location: "Park", ownedBy: SlotOwner.Practitioner(Teacher));
        slot.OpenBooking();
        await repo.AddAsync(slot, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new DiscardOwnDraftHandler(repo).HandleAsync(new DiscardOwnDraftCommand(slot.Id, Teacher), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.NotNull(await repo.FindByIdAsync(slot.Id, CancellationToken.None));
    }

    [Fact]
    public async Task AStudiosDraft_AndAMissingSlot_ReadAsNotFound()
    {
        var repo = new FakeScheduleSlotRepository();
        var studio = TenantId.New();
        var studios = ScheduleSlot.CreateDraft(studio, "Студійне");
        await repo.AddAsync(studios, CancellationToken.None);
        var handler = new DiscardOwnDraftHandler(repo);

        foreach (var id in new[] { studios.Id, ScheduleSlotId.New() })
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.HandleAsync(new DiscardOwnDraftCommand(id, Teacher), CancellationToken.None));
            Assert.Equal("schedule.slot_not_found", ex.Message);
        }

        Assert.NotNull(await repo.FindByIdAsync(studios.Id, CancellationToken.None));
    }

    // Review of #8199: a draft PLACED in a studio's hall is the studio's by venue and the person's by owner. Opening it through the practitioner's door asks who owns it, so another
    // person — who may hold a tenant id or a slot id they were never given — cannot open it.
    [Fact]
    public async Task APlacedDraftOfSomeoneElse_IsNotOpenedThroughThePractitionersDoor()
    {
        var repo = new FakeScheduleSlotRepository();
        var studio = TenantId.New();
        var slot = ScheduleSlot.CreateDraft(null, "Моя практика", SlotOwner.Practitioner(Teacher));
        slot.PlaceInLeasedHall(studio, HallId.New());
        await repo.AddAsync(slot, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new OpenSlotForBookingHandler(repo).HandleAsync(new OpenSlotForBookingCommand(null, slot.Id, PlatformActorId.New()), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Equal(ScheduleSlotStatus.Draft, (await repo.FindByIdAsync(slot.Id, CancellationToken.None))!.Status);
    }
}


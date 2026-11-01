// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #9204 — «Видалити чернетку»: a draft goes without a reason, a class that was opened for booking does not, and one space cannot delete another's draft.
public sealed class DeleteDraftSlotHandlerTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private static async Task<ScheduleSlot> AddAsync(FakeScheduleSlotRepository repo, ScheduleSlot slot)
    {
        await repo.AddAsync(slot, CancellationToken.None);
        return slot;
    }

    private static Task DeleteAsync(FakeScheduleSlotRepository repo, DeleteDraftSlotCommand command)
        => new DeleteDraftSlotHandler(repo).HandleAsync(command, CancellationToken.None);

    [Fact]
    public async Task AStudiosDraft_IsRemoved_WithoutAReason()
    {
        var repo = new FakeScheduleSlotRepository();
        var draft = await AddAsync(repo, ScheduleSlot.CreateDraft(Studio, "Ранкова практика"));

        await DeleteAsync(repo, new DeleteDraftSlotCommand(Studio, draft.Id));

        Assert.Null(await repo.FindByIdAsync(draft.Id, CancellationToken.None));
    }

    [Fact]
    public async Task AnUnfinishedDraft_ThatWasNeverOpened_IsRemovedToo()
    {
        var repo = new FakeScheduleSlotRepository();
        var draft = await AddAsync(repo, ScheduleSlot.CreateDraft(Studio, "Без часу"));
        Assert.True(draft.CreationPending);

        await DeleteAsync(repo, new DeleteDraftSlotCommand(Studio, draft.Id));

        Assert.Null(await repo.FindByIdAsync(draft.Id, CancellationToken.None));
    }

    [Fact]
    public async Task AnotherSpacesDraft_ReadsAsNotFound_AndStays()
    {
        var repo = new FakeScheduleSlotRepository();
        var draft = await AddAsync(repo, ScheduleSlot.CreateDraft(Studio, "Ранкова практика"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => DeleteAsync(repo, new DeleteDraftSlotCommand(TenantId.New(), draft.Id)));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.NotNull(await repo.FindByIdAsync(draft.Id, CancellationToken.None));
    }

    [Fact]
    public async Task AClassOpenedForBooking_IsNotADraft_AndStays()
    {
        var repo = new FakeScheduleSlotRepository();
        var start = new DateTimeOffset(2099, 1, 5, 10, 0, 0, TimeSpan.Zero);
        var slot = ScheduleSlot.Create(Studio, "Опубліковане", new TimeRange(start, start.AddHours(1)), 10, "Hatha", HallId.New());
        slot.OpenBooking();
        var opened = await AddAsync(repo, slot);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => DeleteAsync(repo, new DeleteDraftSlotCommand(Studio, opened.Id)));

        Assert.Equal("schedule.slot_not_a_draft", ex.Message);
        Assert.NotNull(await repo.FindByIdAsync(opened.Id, CancellationToken.None));
    }

    [Fact]
    public async Task AVenuelessDraft_IsRemovedByItsOwner()
    {
        var repo = new FakeScheduleSlotRepository();
        var draft = await AddAsync(repo, ScheduleSlot.CreateDraft(null, "Моя практика", SlotOwner.Practitioner(Teacher)));

        await DeleteAsync(repo, new DeleteDraftSlotCommand(null, draft.Id, Teacher));

        Assert.Null(await repo.FindByIdAsync(draft.Id, CancellationToken.None));
    }

    [Fact]
    public async Task AVenuelessDraft_ReadsAsNotFound_ToSomeoneElseAndToNoActor()
    {
        var repo = new FakeScheduleSlotRepository();
        var draft = await AddAsync(repo, ScheduleSlot.CreateDraft(null, "Моя практика", SlotOwner.Practitioner(Teacher)));

        var other = await Assert.ThrowsAsync<InvalidOperationException>(() => DeleteAsync(repo, new DeleteDraftSlotCommand(null, draft.Id, PlatformActorId.New())));
        var anonymous = await Assert.ThrowsAsync<InvalidOperationException>(() => DeleteAsync(repo, new DeleteDraftSlotCommand(null, draft.Id)));

        Assert.Equal("schedule.slot_not_found", other.Message);
        Assert.Equal("schedule.slot_not_found", anonymous.Message);
        Assert.NotNull(await repo.FindByIdAsync(draft.Id, CancellationToken.None));
    }
}

// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7347 / D52-R15 — «Обрати новий час»: a class moved after an alarm opens its host's item, and the new time or a cancellation closes it. Through the real handlers
// and the real repository, fed the payload exactly as the outbox stores it. The studio's class is addressed to the space; a class with no studio to the practitioner.
public sealed class MovedClassActionItemTests : IDisposable
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = Now.AddHours(1);

    private readonly NotificationsDbContext _db = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly FixedTime _time = new(Now);

    public void Dispose() => _db.Dispose();

    private ActionItemRepository Repo() => new(_db);

    private Task<List<ActionItem>> AllAsync() => _db.ActionItems.AsNoTracking().ToListAsync();

    private ScheduleSlot MovedSlot(TenantId? tenant, PlatformActorId? owner = null, bool moved = true)
    {
        var slot = ScheduleSlot.Create(
            tenant, "Yoga", new TimeRange(Start, Start.AddHours(1)), 8, "Hatha", null,
            ownedBy: tenant is null ? SlotOwner.Practitioner(owner ?? PlatformActorId.New()) : null, location: tenant is null ? "вул. Хрещатик 1" : null);
        slot.OpenBooking();
        if (moved)
        {
            slot.EnterAlarm(Start.AddMinutes(10));
            slot.MoveFromAlarm(Start.AddMinutes(55));
        }

        _slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(slot));
        return slot;
    }

    private Task MovedAsync(ScheduleSlot slot)
    {
        var moved = new ClassMovedPending(slot.TenantId, slot.Id, Now, Start);
        return new MovedClassOnClassMovedPendingActionItemHandler(new CreateActionItemHandler(Repo()), _slots, _time).HandleAsync(
            OutboxMessage.For(slot.TenantId, typeof(ClassMovedPending).FullName!, JsonSerializer.Serialize(moved), Now), CancellationToken.None);
    }

    private Task ChosenAsync(ScheduleSlot slot)
    {
        var chosen = new ClassNewTimeChosen(slot.TenantId, slot.Id, Now, Start, Start.AddDays(7), Start.AddDays(7).AddHours(1));
        return new MovedClassOnNewTimeChosenActionItemHandler(new ResolveActionItemsHandler(Repo()), _time).HandleAsync(
            OutboxMessage.For(slot.TenantId, typeof(ClassNewTimeChosen).FullName!, JsonSerializer.Serialize(chosen), Now), CancellationToken.None);
    }

    private Task CancelledAsync(ScheduleSlot slot)
    {
        var cancelled = new ClassCancelled(slot.TenantId, slot.Id, Now, "manual", true);
        return new MovedClassOnClassCancelledActionItemHandler(new ResolveActionItemsHandler(Repo()), _time).HandleAsync(
            OutboxMessage.For(slot.TenantId, typeof(ClassCancelled).FullName!, JsonSerializer.Serialize(cancelled), Now), CancellationToken.None);
    }

    [Fact]
    public async Task AMovedStudioClass_OpensOneItem_ForTheSpace_WithNoDeadline_AndTheOldTime()
    {
        var slot = MovedSlot(Studio);

        await MovedAsync(slot);
        await MovedAsync(slot);

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.MovedClass, item.Type);
        Assert.Equal(ActionItemRecipient.ForSpace(Studio).Value, item.RecipientRef);
        Assert.Equal(slot.Id.Value, item.SubjectId);
        Assert.Equal(Studio, item.TenantId);
        Assert.Null(item.DeadlineUtc);
        Assert.Equal(Start, item.ClassStartsAtUtc);
    }

    [Fact]
    public async Task AMovedClassWithNoStudio_OpensAnItem_AddressedToThePractitioner_WithNoTenant()
    {
        var owner = PlatformActorId.New();

        await MovedAsync(MovedSlot(null, owner));

        var item = Assert.Single(await AllAsync());
        Assert.Equal(RecipientRef.ForActor(owner.Value).ToString(), item.RecipientRef);
        Assert.Null(item.TenantId);
    }

    [Fact]
    public async Task AReplayAfterTheHostChoseATime_OpensNothing()
    {
        await MovedAsync(MovedSlot(Studio, moved: false));

        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task TheNewTime_ClosesTheItem()
    {
        var slot = MovedSlot(Studio);
        await MovedAsync(slot);

        await ChosenAsync(slot);

        Assert.NotEqual(ActionItemStatus.Open, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task ACancellation_ClosesTheItem()
    {
        var slot = MovedSlot(Studio);
        await MovedAsync(slot);

        await CancelledAsync(slot);

        Assert.NotEqual(ActionItemStatus.Open, Assert.Single(await AllAsync()).Status);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

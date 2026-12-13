// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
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
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #7677 (D50-S4, board ScnWarn) — what closes the «записано 2 з 12 · провести / перенести / скасувати» row of «Потребує дії».
public sealed class LowAttendanceActionItemTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2099, 5, 25, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = Now.AddHours(5);

    private readonly NotificationsDbContext _notifications = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private readonly FixedTime _time = new(Now);
    private readonly TenantId _tenant = TenantId.New();
    private readonly PlatformActorId _leader = PlatformActorId.New();
    private readonly ScheduleSlotId _slot = ScheduleSlotId.New();

    public void Dispose() => _notifications.Dispose();

    private async Task OpenAsync(Guid slot)
    {
        await new CreateActionItemHandler(new ActionItemRepository(_notifications)).HandleAsync(
            new CreateActionItemCommand(
                _tenant, ActionItemRecipient.From(RecipientRef.ForActor(_leader.Value)), ActionItemType.LowAttendance, ActionItemSubjectKind.Slot, slot, Now, Start, Start, Now),
            CancellationToken.None);
    }

    private Task<List<ActionItem>> AllAsync() => _notifications.ActionItems.AsNoTracking().ToListAsync();

    private static OutboxMessage Message<T>(T domainEvent) =>
        OutboxMessage.For(TenantId.Platform, typeof(T).FullName!, JsonSerializer.Serialize(domainEvent), Now);

    private LowAttendanceOnBookingConfirmedActionItemHandler ConfirmedHandler(int? minimum, int booked)
    {
        var slot = ScheduleSlot.Create(_tenant, "Вечірня віньяса", new TimeRange(Start, Start.AddHours(1)), capacity: 12, discipline: "yoga", HallId.New());
        slot.OpenBooking();
        if (minimum is { } min)
            slot.SetMinBookingsRule(new MinBookingsRule(min, 3));
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(slot));
        var count = Substitute.For<ISlotBookedCountReader>();
        count.CountAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(booked));
        return new LowAttendanceOnBookingConfirmedActionItemHandler(new ResolveActionItemsHandler(new ActionItemRepository(_notifications)), slots, count, _time);
    }

    private static BookingConfirmed Confirmed(Guid slot) =>
        new(null, BookingId.New(), BookingSubject.OfActor(PlatformActorId.New()), new BookingSlotId(slot), null, false, Now);

    [Fact]
    public async Task ACancelledClass_ClosesTheRow()
    {
        await OpenAsync(_slot.Value);
        var handler = new LowAttendanceOnClassCancelledActionItemHandler(new ResolveActionItemsHandler(new ActionItemRepository(_notifications)), _time);

        await handler.HandleAsync(Message(new ClassCancelled(_tenant, _slot, Now, "cancelled", true)), CancellationToken.None);

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task ACancelledClass_LeavesTheRowOfAnotherClassOpen()
    {
        await OpenAsync(_slot.Value);
        var handler = new LowAttendanceOnClassCancelledActionItemHandler(new ResolveActionItemsHandler(new ActionItemRepository(_notifications)), _time);

        await handler.HandleAsync(Message(new ClassCancelled(_tenant, ScheduleSlotId.New(), Now, "cancelled", true)), CancellationToken.None);

        Assert.Equal(ActionItemStatus.Open, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task ABookingThatReachesTheMinimum_ClosesTheRow()
    {
        await OpenAsync(_slot.Value);

        await ConfirmedHandler(minimum: 4, booked: 4).HandleAsync(Message(Confirmed(_slot.Value)), CancellationToken.None);

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task ABookingThatStaysBelowTheMinimum_LeavesTheRowOpen()
    {
        await OpenAsync(_slot.Value);

        await ConfirmedHandler(minimum: 4, booked: 3).HandleAsync(Message(Confirmed(_slot.Value)), CancellationToken.None);

        Assert.Equal(ActionItemStatus.Open, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task AClassWithNoMinimum_IsLeftAlone()
    {
        await OpenAsync(_slot.Value);

        await ConfirmedHandler(minimum: null, booked: 9).HandleAsync(Message(Confirmed(_slot.Value)), CancellationToken.None);

        Assert.Equal(ActionItemStatus.Open, Assert.Single(await AllAsync()).Status);
    }
}

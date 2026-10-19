// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;
using BookingBookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using BookingSubject = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Component;

// #7376 (D17-O2) — «Приєднатися»: a confirmed booking on an ONLINE class opens the participant's action from 15 minutes before
// the start to the end of the class, and a cancelled booking closes it. Through the real handlers and the real repository, fed the
// payload exactly as the outbox stores it. The in-person case is the control for every test that expects an item.
public sealed class JoinOnlineActionItemTests : IDisposable
{
    private static readonly TenantId Studio = TenantId.New();
    // ScheduleSlot.Create refuses a start in the past against the real clock, so the test's "now" is the real one, truncated to the second.
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    private static readonly DateTimeOffset Start = Now.AddHours(2);
    private const string Room = "https://zoom.us/j/123456789";

    private readonly NotificationsDbContext _db = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private FixedTime _time = new(Now);

    public void Dispose() => _db.Dispose();

    private ActionItemRepository Repo() => new(_db);

    private Task<List<ActionItem>> AllAsync() => _db.ActionItems.AsNoTracking().ToListAsync();

    private ScheduleSlot StoredSlot(ClassFormat format, TenantId? tenant = null)
    {
        var from = Start;
        var slot = format == ClassFormat.Online
            ? ScheduleSlot.Create(tenant ?? Studio, "Yoga online", new(from, from.AddHours(1)), 12, "Hatha", null, format: format, meetingLink: Room)
            : ScheduleSlot.Create(tenant ?? Studio, "Yoga", new(from, from.AddHours(1)), 12, "Hatha", null);
        _slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(slot));
        return slot;
    }

    private Task ConfirmAsync(ScheduleSlot slot, BookingSubject subject, TenantId? tenant)
    {
        var confirmed = new BookingConfirmed(tenant, BookingBookingId.New(), subject, new BookingSlotId(slot.Id.Value), null, false, Now);
        return new JoinOnlineOnBookingConfirmedActionItemHandler(new CreateActionItemHandler(Repo()), _slots, _time).HandleAsync(
            OutboxMessage.For(tenant, typeof(BookingConfirmed).FullName!, JsonSerializer.Serialize(confirmed), Now), CancellationToken.None);
    }

    private Task CancelAsync(ScheduleSlot slot, BookingSubject subject, TenantId? tenant)
    {
        var cancelled = new BookingCancelled(tenant, BookingBookingId.New(), subject, new BookingSlotId(slot.Id.Value), Now, "client_cancelled");
        return new JoinOnlineOnBookingCancelledActionItemHandler(new ResolveActionItemsHandler(Repo()), _time).HandleAsync(
            OutboxMessage.For(tenant, typeof(BookingCancelled).FullName!, JsonSerializer.Serialize(cancelled), Now), CancellationToken.None);
    }

    private static BookingSubject AClient() => BookingSubject.OfClient(new BookingClientId(Guid.NewGuid()));

    [Fact]
    public async Task AConfirmedBookingOnAnOnlineClass_OpensAnItem_VisibleFifteenMinutesBeforeTheStart_UntilTheEnd()
    {
        var slot = StoredSlot(ClassFormat.Online);
        var client = AClient();

        await ConfirmAsync(slot, client, Studio);

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.JoinOnline, item.Type);
        Assert.Equal(RecipientRef.ForClient(client.Id).ToString(), item.RecipientRef);
        Assert.Equal(slot.Id.Value, item.SubjectId);
        Assert.Equal(Studio, item.TenantId);
        Assert.Equal(Start.AddMinutes(-15), item.VisibleFromUtc);
        Assert.Equal(Start.AddHours(1), item.DeadlineUtc);
        Assert.Equal(Start, item.ClassStartsAtUtc);
        Assert.False(item.IsVisibleAt(Start.AddMinutes(-16)));
        Assert.True(item.IsVisibleAt(Start.AddMinutes(-15)));
    }

    [Fact]
    public async Task AStudioLessBookingOfAPerson_OpensAnItem_AddressedToThePerson_WithNoTenant()
    {
        var slot = StoredSlot(ClassFormat.Online);
        var person = PlatformActorId.New();

        await ConfirmAsync(slot, BookingSubject.OfActor(person), tenant: null);

        var item = Assert.Single(await AllAsync());
        Assert.Equal(RecipientRef.ForActor(person.Value).ToString(), item.RecipientRef);
        Assert.Null(item.TenantId);
    }

    [Fact]
    public async Task ABookingOnAnInPersonClass_OpensNothing()
    {
        await ConfirmAsync(StoredSlot(ClassFormat.InPerson), AClient(), Studio);

        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task ACancelledClass_AnEndedClass_OrAMissingSlot_OpenNothing()
    {
        var cancelled = StoredSlot(ClassFormat.Online);
        cancelled.Cancel("host_cancelled", Now);
        await ConfirmAsync(cancelled, AClient(), Studio);

        _time = new FixedTime(Start.AddHours(2));
        await ConfirmAsync(StoredSlot(ClassFormat.Online), AClient(), Studio);
        _time = new FixedTime(Now);

        var missing = StoredSlot(ClassFormat.Online);
        _slots.FindByIdAsync(missing.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<ScheduleSlot?>(null));
        await ConfirmAsync(missing, AClient(), Studio);

        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task ARedeliveredConfirmation_LeavesOneItem()
    {
        var slot = StoredSlot(ClassFormat.Online);
        var client = AClient();

        await ConfirmAsync(slot, client, Studio);
        await ConfirmAsync(slot, client, Studio);

        Assert.Single(await AllAsync());
    }

    [Fact]
    public async Task ACancelledBooking_ClosesOnlyThatParticipantsItem()
    {
        var slot = StoredSlot(ClassFormat.Online);
        var leaver = AClient();
        var stayer = AClient();
        await ConfirmAsync(slot, leaver, Studio);
        await ConfirmAsync(slot, stayer, Studio);

        await CancelAsync(slot, leaver, Studio);

        var items = await AllAsync();
        Assert.Equal(2, items.Count);
        Assert.False(items.Single(i => i.RecipientRef == RecipientRef.ForClient(leaver.Id).ToString()).IsOpen);
        Assert.True(items.Single(i => i.RecipientRef == RecipientRef.ForClient(stayer.Id).ToString()).IsOpen);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Online;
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

// INV-SCH-020 (#8950, layer 3) — «Додайте адресу заняття»: an in-person class with no studio that predates the rule has no place, and its owner is asked for one.
// Through the real sweeper, handlers and repository; only the slot read is a double.
public sealed class ClassPlaceItemTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2099, 1, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = Now.AddDays(5);
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private readonly NotificationsDbContext _db = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly TimeProvider _time = new FixedTime(Now);

    public void Dispose() => _db.Dispose();

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private ActionItemRepository Repo() => new(_db);

    private Task<List<ActionItem>> AllAsync() => _db.ActionItems.AsNoTracking().ToListAsync();

    private ClassPlaceItemSweeper Sweeper(IReadOnlyList<ScheduleSlot> candidates, bool on = true)
    {
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetAllBookingOpenByDateRangeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(candidates);
        IReleaseFlagGate flags = on ? new OnlyReleaseFlagGate(ReleaseFlags.SchedulingClassPlaceItem) : new OffReleaseFlagGate();
        return new ClassPlaceItemSweeper(slots, new CreateActionItemHandler(Repo()), flags,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ClassPlaceItemSweeper>.Instance);
    }

    // A class made before the rule: the historical fixture is the one door that still makes a studio-less in-person class with no place.
    private static ScheduleSlot NoPlaceClass(PlatformActorId? owner = null, string? location = null)
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(
            null, "Street Yoga", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", null,
            location: location, ownedBy: SlotOwner.Practitioner(owner ?? Teacher));
        slot.OpenBooking(nowUtc: Now);
        return slot;
    }

    private Task PlaceSetAsync(ScheduleSlot slot) =>
        new ClassPlaceOnPlaceSetActionItemHandler(new ResolveActionItemsHandler(Repo()), _time).HandleAsync(
            OutboxMessage.For(slot.TenantId, typeof(ClassPlaceSet).FullName!, JsonSerializer.Serialize(new ClassPlaceSet(slot.TenantId, slot.Id, Now)), Now),
            CancellationToken.None);

    private Task CancelledAsync(ScheduleSlot slot) =>
        new ClassPlaceOnClassCancelledActionItemHandler(new ResolveActionItemsHandler(Repo()), _time).HandleAsync(
            OutboxMessage.For(
                slot.TenantId, typeof(ClassCancelled).FullName!,
                JsonSerializer.Serialize(new ClassCancelled(slot.TenantId, slot.Id, Now, "host_cancelled", true)), Now),
            CancellationToken.None);

    [Fact]
    public async Task AClassWithNoStudioAndNoPlace_OpensAnItemForItsPractitioner()
    {
        var slot = NoPlaceClass();

        Assert.Equal(1, await Sweeper([slot]).SweepAsync(Now, CancellationToken.None));

        var item = Assert.Single(await AllAsync());
        Assert.Equal(RecipientRef.ForActor(Teacher.Value).ToString(), item.RecipientRef);
        Assert.Equal(ActionItemType.ClassPlace, item.Type);
        Assert.Null(item.TenantId);
        Assert.Equal(slot.ScheduledRange.StartUtc, item.ClassStartsAtUtc);
        Assert.Equal(slot.ScheduledRange.EndUtc, item.DeadlineUtc);
        Assert.True(item.IsOpen);
    }

    [Fact]
    public async Task ASecondSweep_OpensNothingMore()
    {
        var slot = NoPlaceClass();
        await Sweeper([slot]).SweepAsync(Now, CancellationToken.None);

        Assert.Equal(0, await Sweeper([slot]).SweepAsync(Now.AddMinutes(5), CancellationToken.None));

        Assert.Single(await AllAsync());
    }

    [Fact]
    public async Task AClassThatHasAPlace_OpensNone()
    {
        Assert.Equal(0, await Sweeper([NoPlaceClass(location: "Park")]).SweepAsync(Now, CancellationToken.None));

        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task AStudiosClass_AnOnlineClass_AndAClassInAHall_OpenNone()
    {
        var studios = ScheduleSlot.Create(TenantId.New(), "Morning Yoga", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", null);
        var online = ScheduleSlot.Create(
            null, "Zoom", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", null,
            ownedBy: SlotOwner.Practitioner(Teacher), format: ClassFormat.Online, meetingLink: "https://zoom.us/j/123456789");
        var inAHall = ScheduleSlot.CreateDraft(null, "Pop-up", SlotOwner.Practitioner(Teacher), new TimeRange(Start, Start.AddHours(1)), 8, "Hatha");
        inAHall.PlaceInLeasedHall(TenantId.New(), HallId.New());

        Assert.Equal(0, await Sweeper([studios, online, inAHall]).SweepAsync(Now, CancellationToken.None));

        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task AClassThatHasEnded_OpensNone()
    {
        Assert.Equal(0, await Sweeper([NoPlaceClass()]).SweepAsync(Start.AddHours(2), CancellationToken.None));

        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task WithTheFlagOff_NothingIsOpened()
    {
        Assert.Equal(0, await Sweeper([NoPlaceClass()], on: false).SweepAsync(Now, CancellationToken.None));

        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task TheItemClosesWhenThePlaceIsSet()
    {
        var slot = NoPlaceClass();
        await Sweeper([slot]).SweepAsync(Now, CancellationToken.None);

        await PlaceSetAsync(slot);

        Assert.NotEqual(ActionItemStatus.Open, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task TheItemClosesWhenTheClassIsCancelled()
    {
        var slot = NoPlaceClass();
        await Sweeper([slot]).SweepAsync(Now, CancellationToken.None);

        await CancelledAsync(slot);

        Assert.NotEqual(ActionItemStatus.Open, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task ARedeliveredPlaceSet_ForAClassThatNeverHadAnItem_ChangesNothing()
    {
        var slot = NoPlaceClass();

        await PlaceSetAsync(slot);

        Assert.Empty(await AllAsync());
    }
}

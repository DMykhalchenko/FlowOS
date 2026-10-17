// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7384 — the quota and the link are checked before anything changes; a retry is safe; only the owner moves a class.
public sealed class MoveSlotOnlineHandlerTests
{
    private const string Room = "https://zoom.us/j/123456789?room=main";
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Monday = NextMonday(DateTimeOffset.UtcNow.AddDays(30));

    private static DateTimeOffset NextMonday(DateTimeOffset from)
    {
        var d = from.UtcDateTime.Date;
        while (d.DayOfWeek != DayOfWeek.Monday) d = d.AddDays(1);
        return new DateTimeOffset(d.AddHours(10), TimeSpan.Zero);
    }

    private readonly FakeScheduleSlotRepository _repo = new();
    private readonly PlatformActorId _teacher = PlatformActorId.New();

    private MoveSlotOnlineHandler Handler(FakeProEntitlementQuery quota) => new(_repo, quota);

    private async Task<ScheduleSlot> InPersonAsync(DateTimeOffset start, PlatformActorId? owner = null)
    {
        var slot = ScheduleSlot.Create(
            Studio, "Хатха", new TimeRange(start, start.AddHours(1)), 10, "yoga", HallId.New(), ownedBy: SlotOwner.Practitioner(owner ?? _teacher));
        await _repo.AddAsync(slot, default);
        return slot;
    }

    private async Task<ScheduleSlot> OnlineAsync(DateTimeOffset start)
    {
        var slot = ScheduleSlot.Create(
            Studio, "Online", new TimeRange(start, start.AddHours(1)), 10, "yoga", null, ownedBy: SlotOwner.Practitioner(_teacher),
            format: ClassFormat.Online, meetingLink: "https://zoom.us/j/555555555");
        await _repo.AddAsync(slot, default);
        return slot;
    }

    [Fact]
    public async Task WithinTheQuota_TheClassMovesOnline()
    {
        var slot = await InPersonAsync(Monday);

        await Handler(new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1))
            .HandleAsync(new MoveSlotOnlineCommand(slot.Id, Room, RequestingActorId: _teacher), default);

        Assert.Equal(ClassFormat.Online, slot.Format);
        Assert.Null(slot.HallId);
    }

    [Fact]
    public async Task ATakenWeekWithoutPro_IsRefused_AndNothingIsChanged()
    {
        await OnlineAsync(Monday.AddDays(1));
        var slot = await InPersonAsync(Monday);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(new FakeProEntitlementQuery(actorIsPro: false, freeOnlineClassesPerWeek: 1))
                .HandleAsync(new MoveSlotOnlineCommand(slot.Id, Room, RequestingActorId: _teacher), default));

        Assert.Equal("platform.quota_exceeded.online_classes", ex.Message);
        Assert.Equal(ClassFormat.InPerson, slot.Format);
        Assert.NotNull(slot.HallId);
        Assert.Null(slot.MeetingLink);
    }

    [Fact]
    public async Task WithPro_ATakenWeekDoesNotMatter()
    {
        await OnlineAsync(Monday.AddDays(1));
        var slot = await InPersonAsync(Monday);

        await Handler(new FakeProEntitlementQuery(actorIsPro: true))
            .HandleAsync(new MoveSlotOnlineCommand(slot.Id, Room, RequestingActorId: _teacher), default);

        Assert.Equal(ClassFormat.Online, slot.Format);
    }

    // A retry after a failure further along the operation must succeed even though the class is now itself the one that fills the week.
    [Fact]
    public async Task ARepeatOnAClassAlreadyMoved_IsASuccess_NotRefusedByItsOwnPlace()
    {
        var slot = await InPersonAsync(Monday);
        var handler = Handler(new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1));
        await handler.HandleAsync(new MoveSlotOnlineCommand(slot.Id, Room, RequestingActorId: _teacher), default);

        await handler.HandleAsync(new MoveSlotOnlineCommand(slot.Id, Room, RequestingActorId: _teacher), default);

        Assert.Equal(ClassFormat.Online, slot.Format);
    }

    // #7389 — several classes at once: the quota is asked about ALL of their weeks before the first changes.
    [Fact]
    public async Task SeveralClasses_AreRefusedTogether_WhenTheyWouldOverfillTheWeek_AndNoneMoves()
    {
        await OnlineAsync(Monday.AddDays(2));
        var first = await InPersonAsync(Monday);
        var second = await InPersonAsync(Monday.AddHours(2));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 2))
                .HandleManyAsync([first.Id, second.Id], Room, null, _teacher, default));

        Assert.Equal("platform.quota_exceeded.online_classes", ex.Message);
        Assert.Equal(ClassFormat.InPerson, first.Format);
        Assert.Equal(ClassFormat.InPerson, second.Format);
    }

    [Fact]
    public async Task SeveralClasses_MoveTogether_WhenTheyFit_AndARepeatSkipsTheOnesAlreadyMoved()
    {
        var first = await InPersonAsync(Monday);
        var second = await InPersonAsync(Monday.AddHours(2));
        var handler = Handler(new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 2));

        await handler.HandleManyAsync([first.Id, second.Id], Room, null, _teacher, default);
        await handler.HandleManyAsync([first.Id, second.Id], Room, null, _teacher, default);

        Assert.Equal(ClassFormat.Online, first.Format);
        Assert.Equal(ClassFormat.Online, second.Format);
    }

    [Fact]
    public async Task SeveralClasses_OneOfWhichIsNotTheCallers_AreAllRefused_AndNoneMoves()
    {
        var mine = await InPersonAsync(Monday);
        var notMine = await InPersonAsync(Monday.AddHours(2), owner: PlatformActorId.New());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(new FakeProEntitlementQuery(actorIsPro: true))
                .HandleManyAsync([mine.Id, notMine.Id], Room, null, _teacher, default));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        Assert.Equal(ClassFormat.InPerson, mine.Format);
    }

    [Fact]
    public async Task ABadLink_IsRefused_BeforeTheQuotaIsAsked()
    {
        var slot = await InPersonAsync(Monday);
        var quota = new FakeProEntitlementQuery(freeOnlineClassesPerWeek: 1);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(quota).HandleAsync(new MoveSlotOnlineCommand(slot.Id, "nope", RequestingActorId: _teacher), default));

        Assert.Empty(quota.ActorsAsked);
        Assert.Equal(ClassFormat.InPerson, slot.Format);
    }

    [Fact]
    public async Task OnlyTheOwnerMovesAClass_AndAStrangerSeesNoSuchSlot()
    {
        var slot = await InPersonAsync(Monday);

        var other = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(new FakeProEntitlementQuery(actorIsPro: true))
                .HandleAsync(new MoveSlotOnlineCommand(slot.Id, Room, RequestingActorId: PlatformActorId.New()), default));
        var nobody = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(new FakeProEntitlementQuery(actorIsPro: true))
                .HandleAsync(new MoveSlotOnlineCommand(slot.Id, Room), default));

        Assert.Equal("schedule.slot_not_found", other.Message);
        Assert.Equal("schedule.slot_not_found", nobody.Message);
        Assert.Equal(ClassFormat.InPerson, slot.Format);
    }

    [Fact]
    public async Task AnUnknownSlot_IsTheSameRefusal()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(new FakeProEntitlementQuery(actorIsPro: true))
                .HandleAsync(new MoveSlotOnlineCommand(ScheduleSlotId.New(), Room, RequestingActorId: _teacher), default));

        Assert.Equal("schedule.slot_not_found", ex.Message);
    }
}

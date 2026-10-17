// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7904 — placing a draft needs a lease that covers the class; a lapsed or missing one, another studio's hall, or someone else's draft changes nothing.
public sealed class PlaceDraftInLeasedHallHandlerTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddDays(5);

    private readonly TenantId _studio = TenantId.New();
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly FakeScheduleSlotRepository _slots = new();
    private readonly FakeHallRepository _halls = new();
    private readonly FakeLeasedHostGrantRepository _grants = new();
    private Hall _hall = null!;

    private async Task<PlaceDraftInLeasedHallHandler> HandlerAsync()
    {
        _hall = Hall.Create(_studio, "Камерний зал", 12);
        await _halls.AddAsync(_hall, default);
        return new PlaceDraftInLeasedHallHandler(_slots, _halls, _grants);
    }

    private async Task<ScheduleSlot> DraftAsync(PlatformActorId? owner = null, int fromHours = 0, int hours = 1)
    {
        var draft = ScheduleSlot.CreateDraft(
            null, "Pop-up", SlotOwner.Practitioner(owner ?? _teacher),
            new TimeRange(Start.AddHours(fromHours), Start.AddHours(fromHours + hours)), 8, "Hatha");
        await _slots.AddAsync(draft, default);
        return draft;
    }

    private void Lease(DateTimeOffset from, DateTimeOffset to, HallId? hall = null, TenantId? studio = null, bool ended = false)
    {
        var grant = LeasedHostGrant.Project(Guid.NewGuid(), studio ?? _studio, _teacher, hall ?? _hall.Id, 0, from, to, DateTimeOffset.UtcNow);
        if (ended)
            grant.MarkEnded(DateTimeOffset.UtcNow);
        _grants.Add(grant);
    }

    private PlaceDraftInLeasedHallCommand Command(ScheduleSlot draft, TenantId? studio = null, HallId? hall = null, PlatformActorId? actor = null) =>
        new(draft.Id, actor ?? _teacher, studio ?? _studio, hall ?? _hall.Id);

    [Fact]
    public async Task WithALeaseOverTheWholeClass_TheDraftIsPlaced_AndStaysThePractitioners()
    {
        var handler = await HandlerAsync();
        var draft = await DraftAsync();
        Lease(Start.AddHours(-1), Start.AddHours(3));

        await handler.HandleAsync(Command(draft), default);

        Assert.Equal(_studio, draft.TenantId);
        Assert.Equal(_hall.Id, draft.HallId);
        Assert.Equal(SlotOwner.Practitioner(_teacher), draft.Owner);
    }

    [Fact]
    public async Task ALeaseThatEndsBeforeTheClassDoes_IsNotEnough()
    {
        var handler = await HandlerAsync();
        var draft = await DraftAsync(hours: 3);
        Lease(Start.AddHours(-1), Start.AddHours(1));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(Command(draft), default));

        Assert.Equal("schedule.no_lease_for_hall", ex.Message);
        Assert.Null(draft.TenantId);
        Assert.Null(draft.HallId);
    }

    [Fact]
    public async Task NoLease_AnEndedLease_AndALeaseOfAnotherHall_PlaceNothing()
    {
        var handler = await HandlerAsync();
        var none = await DraftAsync();
        var ended = await DraftAsync(fromHours: 10);
        var otherHall = await DraftAsync(fromHours: 20);
        Lease(Start.AddHours(9), Start.AddHours(12), ended: true);
        Lease(Start.AddHours(19), Start.AddHours(22), hall: HallId.New());

        foreach (var draft in new[] { none, ended, otherHall })
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(Command(draft), default));
            Assert.Equal("schedule.no_lease_for_hall", ex.Message);
            Assert.Null(draft.HallId);
        }
    }

    [Fact]
    public async Task AnotherStudiosHall_IsNotAPlace_EvenWithALeaseRecordedForIt()
    {
        var handler = await HandlerAsync();
        var draft = await DraftAsync();
        var other = TenantId.New();
        var foreign = Hall.Create(other, "Чужий", 10);
        await _halls.AddAsync(foreign, default);
        Lease(Start.AddHours(-1), Start.AddHours(3), hall: foreign.Id, studio: other);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(Command(draft, studio: _studio, hall: foreign.Id), default));

        Assert.Equal("schedule.hall_not_found", ex.Message);
        Assert.Null(draft.HallId);
    }

    [Fact]
    public async Task SomeoneElsesDraft_AndAMissingSlot_AreTheSameRefusal()
    {
        var handler = await HandlerAsync();
        var theirs = await DraftAsync(owner: PlatformActorId.New());
        Lease(Start.AddHours(-1), Start.AddHours(3));

        var stranger = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(Command(theirs), default));
        var missing = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new PlaceDraftInLeasedHallCommand(ScheduleSlotId.New(), _teacher, _studio, _hall.Id), default));

        Assert.Equal("schedule.slot_not_found", stranger.Message);
        Assert.Equal("schedule.slot_not_found", missing.Message);
        Assert.Null(theirs.HallId);
    }
}

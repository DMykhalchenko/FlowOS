// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// D47-P3 (#10828 layer 3d-2) — the hall at minute precision: the stretches that are not free, to the minute, which an hour bucket (GetHallOccupancyHandler) cannot say.
public sealed class GetHallBusyIntervalsHandlerTests
{
    private const string Kyiv = "Europe/Kyiv";

    // 2030-10-28 is a Monday; Kyiv left summer time on Sunday 27 October 2030, so the 27th has 25 hours and the 28th is UTC+2.
    private static readonly DateOnly Monday = new(2030, 10, 28);
    private static readonly DateTimeOffset LongBefore = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly TenantId _studio = TenantId.New();
    private readonly FakeHallRepository _halls = new();
    private readonly FakeScheduleSlotRepository _slots = new();
    private readonly FakeLeasedHostGrantRepository _grants = new();
    private Hall _hall = null!;

    private async Task<GetHallBusyIntervalsHandler> HandlerAsync()
    {
        _hall = Hall.Create(_studio, "Зал", 12);
        await _halls.AddAsync(_hall, default);
        return new GetHallBusyIntervalsHandler(_halls, _slots, _grants);
    }

    private static DateTimeOffset LocalToUtc(DateOnly day, int hour, int minute = 0) =>
        new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(hour, minute)), TimeZoneInfo.FindSystemTimeZoneById(Kyiv)), TimeSpan.Zero);

    private static TimeOnly Local(DateTimeOffset instant) =>
        TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, TimeZoneInfo.FindSystemTimeZoneById(Kyiv)).DateTime);

    private async Task<ScheduleSlot> AddClassAsync(SlotOwner? owner, DateTimeOffset start, DateTimeOffset end, string title = "Клас", TenantId? tenant = null)
    {
        var slot = ScheduleSlot.Create(tenant ?? _studio, title, new TimeRange(start, end), 10, "yoga", _hall.Id, ownedBy: owner);
        await _slots.AddAsync(slot, default);
        return slot;
    }

    private GetHallBusyIntervalsQuery Query(int days = 1) => new(_studio, _hall.Id, Monday, days, Kyiv);

    [Fact]
    public async Task AnEmptyHall_HasNoBusyStretch()
    {
        var handler = await HandlerAsync();

        var day = Assert.Single(await handler.HandleAsync(Query(), default));

        Assert.Equal(Monday, day.Date);
        Assert.Empty(day.Intervals);
    }

    // The reason this read exists: a class from 19:30 to 20:30 is not «the hours 19 and 20».
    [Fact]
    public async Task AClassOnTheHalfHour_IsReturnedToTheMinute()
    {
        var handler = await HandlerAsync();
        await AddClassAsync(SlotOwner.Studio(_studio), LocalToUtc(Monday, 19, 30), LocalToUtc(Monday, 20, 30), "Pilates для спини");

        var day = Assert.Single(await handler.HandleAsync(Query(), default));

        var busy = Assert.Single(day.Intervals);
        Assert.Equal(new TimeOnly(19, 30), Local(busy.StartUtc));
        Assert.Equal(new TimeOnly(20, 30), Local(busy.EndUtc));
        Assert.Equal(HallBusyKind.OwnSchedule, busy.Kind);
        Assert.Equal("Pilates для спини", busy.Title);
    }

    // What a renter holds is the renter's: the studio sees that the hall is taken, not what the class is called.
    [Fact]
    public async Task ARentersClass_IsRented_AndIsNotNamed()
    {
        var handler = await HandlerAsync();
        await AddClassAsync(SlotOwner.Practitioner(PlatformActorId.New()), LocalToUtc(Monday, 14), LocalToUtc(Monday, 15), "Приватне заняття");

        var busy = Assert.Single(Assert.Single(await handler.HandleAsync(Query(), default)).Intervals);

        Assert.Equal(HallBusyKind.Rented, busy.Kind);
        Assert.Null(busy.Title);
    }

    [Fact]
    public async Task AConfirmedRentalWindow_IsRented_AndAnEndedOneIsNot()
    {
        var handler = await HandlerAsync();
        var teacher = PlatformActorId.New();
        _grants.Add(LeasedHostGrant.Project(Guid.NewGuid(), _studio, teacher, _hall.Id, 0, LocalToUtc(Monday, 16, 15), LocalToUtc(Monday, 17, 45), LongBefore));
        var gone = LeasedHostGrant.Project(Guid.NewGuid(), _studio, teacher, _hall.Id, 0, LocalToUtc(Monday, 20), LocalToUtc(Monday, 22), LongBefore);
        gone.MarkEnded(LongBefore);
        _grants.Add(gone);

        var busy = Assert.Single(Assert.Single(await handler.HandleAsync(Query(), default)).Intervals);

        Assert.Equal(HallBusyKind.Rented, busy.Kind);
        Assert.Equal(new TimeOnly(16, 15), Local(busy.StartUtc));
        Assert.Equal(new TimeOnly(17, 45), Local(busy.EndUtc));
        Assert.Null(busy.Title);
    }

    // #7918 — a month of leave to create classes in this hall is not a month of the hall taken.
    [Fact]
    public async Task AStandingGrant_TakesNothing_AndAGrantForNoParticularHallNeither()
    {
        var handler = await HandlerAsync();
        _grants.Add(LeasedHostGrant.Project(
            Guid.NewGuid(), _studio, PlatformActorId.New(), _hall.Id, 0, LocalToUtc(Monday.AddDays(-10), 0), LocalToUtc(Monday.AddDays(20), 0), LongBefore,
            forRentalWindow: false));
        _grants.Add(LeasedHostGrant.Project(
            Guid.NewGuid(), _studio, PlatformActorId.New(), hallId: null, 0, LocalToUtc(Monday, 0), LocalToUtc(Monday.AddDays(7), 0), LongBefore));

        var days = await handler.HandleAsync(Query(days: 3), default);

        Assert.All(days, d => Assert.Empty(d.Intervals));
    }

    [Fact]
    public async Task TheStretchesOfADay_AreSortedByStart_WhateverOrderTheyWereAdded()
    {
        var handler = await HandlerAsync();
        await AddClassAsync(SlotOwner.Studio(_studio), LocalToUtc(Monday, 18), LocalToUtc(Monday, 19), "Вечір");
        await AddClassAsync(SlotOwner.Studio(_studio), LocalToUtc(Monday, 9), LocalToUtc(Monday, 10, 15), "Ранок");
        _grants.Add(LeasedHostGrant.Project(Guid.NewGuid(), _studio, PlatformActorId.New(), _hall.Id, 0, LocalToUtc(Monday, 13), LocalToUtc(Monday, 14), LongBefore));

        var intervals = Assert.Single(await handler.HandleAsync(Query(), default)).Intervals;

        Assert.Equal([new TimeOnly(9, 0), new TimeOnly(13, 0), new TimeOnly(18, 0)], intervals.Select(i => Local(i.StartUtc)));
        Assert.Equal([HallBusyKind.OwnSchedule, HallBusyKind.Rented, HallBusyKind.OwnSchedule], intervals.Select(i => i.Kind));
    }

    // A class that runs past midnight belongs to both days, cut at the border: the picker of the next day must see its first minutes taken.
    [Fact]
    public async Task AClassOverMidnight_IsInBothDays_CutAtTheBorder()
    {
        var handler = await HandlerAsync();
        await AddClassAsync(SlotOwner.Studio(_studio), LocalToUtc(Monday, 23, 30), LocalToUtc(Monday.AddDays(1), 0, 45), "Нічна практика");

        var days = await handler.HandleAsync(Query(days: 2), default);

        var first = Assert.Single(days[0].Intervals);
        Assert.Equal(new TimeOnly(23, 30), Local(first.StartUtc));
        Assert.Equal(LocalToUtc(Monday.AddDays(1), 0), first.EndUtc);
        var second = Assert.Single(days[1].Intervals);
        Assert.Equal(LocalToUtc(Monday.AddDays(1), 0), second.StartUtc);
        Assert.Equal(new TimeOnly(0, 45), Local(second.EndUtc));
        Assert.Equal("Нічна практика", second.Title);
    }

    // A class being edited must not strike out its own time: its own stretch is left out, the neighbour's stays.
    [Fact]
    public async Task TheClassBeingEdited_IsNotBusyForItself_ButItsNeighbourIs()
    {
        var handler = await HandlerAsync();
        var edited = await AddClassAsync(SlotOwner.Studio(_studio), LocalToUtc(Monday, 19), LocalToUtc(Monday, 20), "Моє");
        await AddClassAsync(SlotOwner.Studio(_studio), LocalToUtc(Monday, 21), LocalToUtc(Monday, 22), "Сусіднє");

        var all = Assert.Single(await handler.HandleAsync(Query(), default)).Intervals;
        var withoutOwn = Assert.Single(await handler.HandleAsync(Query() with { ExcludeSlotId = edited.Id.Value }, default)).Intervals;

        Assert.Equal(2, all.Count);
        var neighbour = Assert.Single(withoutOwn);
        Assert.Equal("Сусіднє", neighbour.Title);
    }

    [Fact]
    public async Task AClassOnAnotherDay_IsOnlyInThatDay()
    {
        var handler = await HandlerAsync();
        await AddClassAsync(SlotOwner.Studio(_studio), LocalToUtc(Monday.AddDays(1), 10), LocalToUtc(Monday.AddDays(1), 11));

        var days = await handler.HandleAsync(Query(days: 3), default);

        Assert.Empty(days[0].Intervals);
        Assert.Single(days[1].Intervals);
        Assert.Empty(days[2].Intervals);
    }

    [Fact]
    public async Task ADayOfTheClockChange_ReadsItsStretchesInLocalTime()
    {
        var handler = await HandlerAsync();
        var sunday = Monday.AddDays(-1);
        await AddClassAsync(SlotOwner.Studio(_studio), LocalToUtc(sunday, 10), LocalToUtc(sunday, 11, 30));

        var days = await handler.HandleAsync(Query(days: 2) with { FromDate = sunday }, default);

        var busy = Assert.Single(days[0].Intervals);
        Assert.Equal(new TimeOnly(10, 0), Local(busy.StartUtc));
        Assert.Equal(new TimeOnly(11, 30), Local(busy.EndUtc));
        Assert.Empty(days[1].Intervals);
    }

    [Fact]
    public async Task AnotherStudiosHall_AndAnUnknownHall_AreTheSameRefusal()
    {
        var handler = await HandlerAsync();

        var other = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(Query() with { TenantId = TenantId.New() }, default));
        var unknown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(Query() with { HallId = HallId.New() }, default));

        Assert.Equal("schedule.hall_not_found", other.Message);
        Assert.Equal("schedule.hall_not_found", unknown.Message);
    }

    [Fact]
    public async Task AnotherStudiosClassInTheSameWindow_DoesNotShowUp()
    {
        var handler = await HandlerAsync();
        var neighbour = TenantId.New();
        await AddClassAsync(SlotOwner.Studio(neighbour), LocalToUtc(Monday, 9), LocalToUtc(Monday, 11), tenant: neighbour);

        var day = Assert.Single(await handler.HandleAsync(Query(), default));

        Assert.Empty(day.Intervals);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(GetHallBusyIntervalsHandler.MaxDays + 1)]
    public async Task ARangeOfNoDaysOrTooManyDays_IsRefused(int days)
    {
        var handler = await HandlerAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(Query(days: days), default));

        Assert.Equal("schedule.occupancy_days_invalid", ex.Message);
    }

    // The minute read and the hour read are two views of one hall: an hour is Free exactly when no stretch touches it.
    [Fact]
    public async Task TheMinuteRead_AgreesWithTheHourRead_OnWhichHoursAreTaken()
    {
        var handler = await HandlerAsync();
        await AddClassAsync(SlotOwner.Studio(_studio), LocalToUtc(Monday, 9, 30), LocalToUtc(Monday, 10, 15));
        await AddClassAsync(SlotOwner.Practitioner(PlatformActorId.New()), LocalToUtc(Monday, 14), LocalToUtc(Monday, 15));
        var hourly = await new GetHallOccupancyHandler(_halls, _slots, _grants)
            .HandleAsync(new GetHallOccupancyQuery(_studio, _hall.Id, Monday, 1, Kyiv, LongBefore), default);

        var intervals = Assert.Single(await handler.HandleAsync(Query(), default)).Intervals;

        foreach (var hour in Assert.Single(hourly).Hours)
        {
            var end = hour.StartUtc.AddHours(1);
            var touched = intervals.Any(i => i.StartUtc < end && hour.StartUtc < i.EndUtc);
            Assert.Equal(hour.Kind != HallHourKind.Free, touched);
        }
    }
}

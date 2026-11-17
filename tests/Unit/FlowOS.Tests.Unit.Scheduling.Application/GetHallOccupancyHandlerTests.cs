// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7339 / DEC-228 item 3 — the hours of a hall as Free / OwnSchedule / Rented, and the free hours of the day.
public sealed class GetHallOccupancyHandlerTests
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

    private async Task<GetHallOccupancyHandler> HandlerAsync()
    {
        _hall = Hall.Create(_studio, "Зал", 12);
        await _halls.AddAsync(_hall, default);
        return new GetHallOccupancyHandler(_halls, _slots, _grants);
    }

    private static DateTimeOffset LocalToUtc(DateOnly day, int hour, int minute = 0) =>
        new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(hour, minute)), TimeZoneInfo.FindSystemTimeZoneById(Kyiv)), TimeSpan.Zero);

    private async Task AddClassAsync(SlotOwner? owner, int fromHour, int toHour, TenantId? tenant = null)
    {
        var slot = ScheduleSlot.Create(
            tenant ?? _studio, "Клас", new TimeRange(LocalToUtc(Monday, fromHour), LocalToUtc(Monday, toHour)), 10, "yoga", _hall.Id,
            ownedBy: owner);
        await _slots.AddAsync(slot, default);
    }

    private GetHallOccupancyQuery Query(IReadOnlyDictionary<DayOfWeek, OfferedSpan>? offered = null, int days = 1, DateTimeOffset? now = null) =>
        new(_studio, _hall.Id, Monday, days, Kyiv, now ?? LongBefore, offered);

    private static HallHourKind At(HallDayOccupancy day, int localHour) =>
        day.Hours.Single(h => TimeZoneInfo.ConvertTime(h.StartUtc, TimeZoneInfo.FindSystemTimeZoneById(Kyiv)).Hour == localHour).Kind;

    [Fact]
    public async Task AnEmptyHall_IsFreeAllDay()
    {
        var handler = await HandlerAsync();

        var day = Assert.Single(await handler.HandleAsync(Query(), default));

        Assert.Equal(24, day.Hours.Count);
        Assert.Equal(24, day.FreeHours);
        Assert.All(day.Hours, h => Assert.Equal(HallHourKind.Free, h.Kind));
    }

    [Fact]
    public async Task TheStudiosOwnClass_IsOwnSchedule_AndARentersClass_IsRented()
    {
        var handler = await HandlerAsync();
        await AddClassAsync(SlotOwner.Studio(_studio), 9, 11);
        await AddClassAsync(SlotOwner.Practitioner(PlatformActorId.New()), 14, 15);

        var day = Assert.Single(await handler.HandleAsync(Query(), default));

        Assert.Equal(HallHourKind.OwnSchedule, At(day, 9));
        Assert.Equal(HallHourKind.OwnSchedule, At(day, 10));
        Assert.Equal(HallHourKind.Free, At(day, 11));
        Assert.Equal(HallHourKind.Rented, At(day, 14));
        Assert.Equal(21, day.FreeHours);
    }

    [Fact]
    public async Task AConfirmedRentalWindow_IsRented_AndAnEndedOneIsNot()
    {
        var handler = await HandlerAsync();
        var teacher = PlatformActorId.New();
        var live = Guid.NewGuid();
        var ended = Guid.NewGuid();
        _grants.Add(LeasedHostGrant.Project(live, _studio, teacher, _hall.Id, 0, LocalToUtc(Monday, 16), LocalToUtc(Monday, 18), LongBefore));
        var gone = LeasedHostGrant.Project(ended, _studio, teacher, _hall.Id, 0, LocalToUtc(Monday, 20), LocalToUtc(Monday, 22), LongBefore);
        gone.MarkEnded(LongBefore);
        _grants.Add(gone);

        var day = Assert.Single(await handler.HandleAsync(Query(), default));

        Assert.Equal(HallHourKind.Rented, At(day, 16));
        Assert.Equal(HallHourKind.Rented, At(day, 17));
        Assert.Equal(HallHourKind.Free, At(day, 18));
        Assert.Equal(HallHourKind.Free, At(day, 20));
        Assert.Equal(22, day.FreeHours);
    }

    // #7918 — a month of leave to create classes in this hall is not a month of the hall taken: the grant paints nothing, and the classes
    // the renter creates inside it are the slots that do. A confirmed rental window on the same hall still takes exactly its hours.
    [Fact]
    public async Task AMonthLongStandingGrant_TakesNoHour_WhileARentalWindowInsideItTakesItsOwn()
    {
        var handler = await HandlerAsync();
        var teacher = PlatformActorId.New();
        _grants.Add(LeasedHostGrant.Project(
            Guid.NewGuid(), _studio, teacher, _hall.Id, 0, LocalToUtc(Monday.AddDays(-10), 0), LocalToUtc(Monday.AddDays(20), 0), LongBefore,
            forRentalWindow: false));
        _grants.Add(LeasedHostGrant.Project(
            Guid.NewGuid(), _studio, PlatformActorId.New(), _hall.Id, 0, LocalToUtc(Monday, 16), LocalToUtc(Monday, 18), LongBefore,
            forRentalWindow: true));
        await AddClassAsync(SlotOwner.Practitioner(teacher), 9, 10);

        var days = await handler.HandleAsync(Query(days: 3), default);

        var monday = days[0];
        Assert.Equal(HallHourKind.Rented, At(monday, 9));
        Assert.Equal(HallHourKind.Free, At(monday, 12));
        Assert.Equal(HallHourKind.Rented, At(monday, 16));
        Assert.Equal(HallHourKind.Rented, At(monday, 17));
        Assert.Equal(HallHourKind.Free, At(monday, 18));
        Assert.Equal(21, monday.FreeHours);
        Assert.All(days.Skip(1), d => Assert.Equal(24, d.FreeHours));
    }

    [Fact]
    public async Task AGrantForNoParticularHall_IsAStandingPermission_NotAnOccupation()
    {
        var handler = await HandlerAsync();
        _grants.Add(LeasedHostGrant.Project(
            Guid.NewGuid(), _studio, PlatformActorId.New(), hallId: null, 0, LocalToUtc(Monday, 0), LocalToUtc(Monday.AddDays(7), 0), LongBefore));

        var day = Assert.Single(await handler.HandleAsync(Query(), default));

        Assert.Equal(24, day.FreeHours);
    }

    [Fact]
    public async Task TheStudiosOwnClassWins_OverARentedWindowInTheSameHour()
    {
        var handler = await HandlerAsync();
        await AddClassAsync(SlotOwner.Studio(_studio), 16, 17);
        _grants.Add(LeasedHostGrant.Project(
            Guid.NewGuid(), _studio, PlatformActorId.New(), _hall.Id, 0, LocalToUtc(Monday, 16), LocalToUtc(Monday, 18), LongBefore));

        var day = Assert.Single(await handler.HandleAsync(Query(), default));

        Assert.Equal(HallHourKind.OwnSchedule, At(day, 16));
        Assert.Equal(HallHourKind.Rented, At(day, 17));
    }

    // DEC-362 B-2 — the hours the studio lets the hall: outside them an hour is neither free nor busy, so it is not counted free.
    [Fact]
    public async Task OutsideTheOfferedHours_AnHourIsNotOffered_AndNotCountedFree()
    {
        var handler = await HandlerAsync();
        var offered = new Dictionary<DayOfWeek, OfferedSpan> { [DayOfWeek.Monday] = new(9 * 60, 12 * 60) };

        var day = Assert.Single(await handler.HandleAsync(Query(offered), default));

        Assert.Equal(HallHourKind.NotOffered, At(day, 8));
        Assert.Equal(HallHourKind.Free, At(day, 9));
        Assert.Equal(HallHourKind.Free, At(day, 11));
        Assert.Equal(HallHourKind.NotOffered, At(day, 12));
        Assert.Equal(3, day.FreeHours);
    }

    [Fact]
    public async Task ADayWithNoOfferedSpan_IsNotOfferedAtAll()
    {
        var handler = await HandlerAsync();
        var offered = new Dictionary<DayOfWeek, OfferedSpan> { [DayOfWeek.Tuesday] = new(0, 24 * 60) };

        var days = await handler.HandleAsync(Query(offered, days: 2), default);

        Assert.Equal(0, days[0].FreeHours);
        Assert.Equal(24, days[1].FreeHours);
    }

    [Fact]
    public async Task HoursThatHaveBegun_AreNotOffered()
    {
        var handler = await HandlerAsync();

        var day = Assert.Single(await handler.HandleAsync(Query(now: LocalToUtc(Monday, 10, 30)), default));

        Assert.Equal(HallHourKind.NotOffered, At(day, 10));
        Assert.Equal(HallHourKind.Free, At(day, 11));
        Assert.Equal(13, day.FreeHours);
    }

    [Fact]
    public async Task ADayOfTheClockChange_HasTwentyFiveHours()
    {
        var handler = await HandlerAsync();

        var days = await handler.HandleAsync(Query(days: 2) with { FromDate = Monday.AddDays(-1) }, default);

        Assert.Equal(25, days[0].Hours.Count);
        Assert.Equal(24, days[1].Hours.Count);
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
    public async Task AnotherStudiosClassInTheSameHourWindow_DoesNotShowUp()
    {
        var handler = await HandlerAsync();
        var neighbour = TenantId.New();
        await AddClassAsync(SlotOwner.Studio(neighbour), 9, 11, tenant: neighbour);

        var day = Assert.Single(await handler.HandleAsync(Query(), default));

        Assert.Equal(24, day.FreeHours);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(GetHallOccupancyHandler.MaxDays + 1)]
    public async Task ARangeOfNoDaysOrTooManyDays_IsRefused(int days)
    {
        var handler = await HandlerAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(Query(days: days), default));

        Assert.Equal("schedule.occupancy_days_invalid", ex.Message);
    }
}

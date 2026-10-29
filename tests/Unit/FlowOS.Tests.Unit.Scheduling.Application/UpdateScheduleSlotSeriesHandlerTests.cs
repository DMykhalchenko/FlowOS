// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

public sealed class UpdateScheduleSlotSeriesHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
    private static readonly DateTimeOffset Today = new(2027, 10, 1, 9, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class KyivZone : IScheduleTimeZone
    {
        public TimeZoneInfo Zone => Kyiv;
    }

    // Saturdays at 18:00 on the Kyiv wall clock: 23 and 30 October 2027 are UTC+3, the clocks go back on Sunday 31 October, 6 and 13 November are UTC+2.
    private static DateTimeOffset Saturday1800(int month, int day)
    {
        var local = new DateTime(2027, month, day, 18, 0, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, Kyiv.GetUtcOffset(local)).ToUniversalTime();
    }

    private static readonly (int Month, int Day)[] Saturdays = [(10, 23), (10, 30), (11, 6), (11, 13)];

    private sealed record Rig(
        FakeScheduleSlotRepository Repo,
        FakeHallRepository Halls,
        Hall Hall,
        List<ScheduleSlot> Series,
        UpdateScheduleSlotSeriesHandler Handler,
        UpdateScheduleSlotHandler Single);

    private static async Task<Rig> RigAsync(Guid? groupId = null, (int Month, int Day, int Hour, int Minute)[]? locals = null, DateTimeOffset? today = null, ISlotBookedCountReader? bookedCounts = null)
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);

        var group = groupId ?? Guid.NewGuid();
        var series = new List<ScheduleSlot>();
        foreach (var (month, day, hour, minute) in locals ?? Saturdays.Select(d => (d.Month, d.Day, 18, 0)).ToArray())
        {
            var local = new DateTime(2027, month, day, hour, minute, 0, DateTimeKind.Unspecified);
            var start = new DateTimeOffset(local, Kyiv.GetUtcOffset(local)).ToUniversalTime();
            var slot = ScheduleSlot.Create(Tenant, "Hatha", new TimeRange(start, start.AddHours(1)), 10, "Hatha", hall.Id, recurrenceGroupId: group, eventType: ScheduleEventType.Series);
            await repo.AddAsync(slot, CancellationToken.None);
            series.Add(slot);
        }

        var clock = new FixedClock(today ?? Today);
        var single = new UpdateScheduleSlotHandler(repo, halls, new FakeStudioInstructorRepository(), new FakePractitionerAvailabilityRepository(), new FakeDisciplineTaxonomyReader(), clock, bookedCounts: bookedCounts);
        return new Rig(repo, halls, hall, series, new UpdateScheduleSlotSeriesHandler(single, repo, new KyivZone(), clock), single);
    }

    private static UpdateScheduleSlotCommand Edit(Rig rig, ScheduleSlot anchor, string title, DateTimeOffset? start = null, long? price = null, int seats = 10)
    {
        var from = start ?? anchor.TimeRange!.Value.StartUtc;
        return new UpdateScheduleSlotCommand(Tenant, anchor.Id, title, from, from.AddHours(1), seats, "Hatha", HallId: rig.Hall.Id, PriceKopecks: price, EventType: ScheduleEventType.Series);
    }

    // #9039 — each following class has its own bookings, so one count carried on the command could not judge them all: the reader is asked per class, and the one that cannot
    // take the smaller room is named as a conflict while the others follow.
    [Fact]
    public async Task FewerSeats_RefusesOnlyTheFollowingClassWhoseBookedCountDoesNotFit()
    {
        var reader = new FakeSlotBookedCountReader();
        var rig = await RigAsync(bookedCounts: reader);
        reader.Booked(rig.Series[1].Id, 2).Booked(rig.Series[2].Id, 7).Booked(rig.Series[3].Id, 4);

        var result = await rig.Handler.HandleAsync(new UpdateScheduleSlotSeriesCommand(Edit(rig, rig.Series[1], "Hatha", seats: 5)), CancellationToken.None);

        Assert.Equal(5, rig.Series[1].Capacity);
        Assert.Equal(10, rig.Series[2].Capacity);
        Assert.Equal(5, rig.Series[3].Capacity);
        var conflict = Assert.Single(result.Conflicts);
        Assert.Equal(rig.Series[2].Id, conflict.SlotId);
        Assert.Equal("scheduling.capacity_below_booked", conflict.ReasonKey);
    }

    [Fact]
    public async Task ThisAndFollowing_ChangesTheAnchorAndEveryLaterClass_AndLeavesTheEarlierOneAlone()
    {
        var rig = await RigAsync();

        var result = await rig.Handler.HandleAsync(new UpdateScheduleSlotSeriesCommand(Edit(rig, rig.Series[1], "Yin", price: 15000)), CancellationToken.None);

        Assert.Equal(2, result.Changed.Count);
        Assert.Empty(result.Conflicts);
        Assert.Equal("Hatha", rig.Series[0].Title);
        Assert.All(rig.Series.Skip(1), s => Assert.Equal("Yin", s.Title));
        Assert.All(rig.Series.Skip(1), s => Assert.Equal(15000, s.PriceKopecks));
    }

    // The point of shifting the wall clock rather than the UTC difference: 30 October is UTC+3, 6 November UTC+2. Moving the class to 19:00 must make the later
    // ones 19:00 on their own clock (17:00 UTC), not 16:00 UTC, which would read 18:00 in winter.
    [Fact]
    public async Task AnHourLater_IsAnHourLaterOnTheStudiosClock_AcrossTheClocksGoingBack()
    {
        var rig = await RigAsync();
        var moved = rig.Series[1].TimeRange!.Value.StartUtc.AddHours(1);

        await rig.Handler.HandleAsync(new UpdateScheduleSlotSeriesCommand(Edit(rig, rig.Series[1], "Hatha", start: moved)), CancellationToken.None);

        Assert.Equal(new DateTimeOffset(2027, 10, 30, 16, 0, 0, TimeSpan.Zero), rig.Series[1].TimeRange!.Value.StartUtc);
        Assert.Equal(new DateTimeOffset(2027, 11, 6, 17, 0, 0, TimeSpan.Zero), rig.Series[2].TimeRange!.Value.StartUtc);
        Assert.Equal(new DateTimeOffset(2027, 11, 13, 17, 0, 0, TimeSpan.Zero), rig.Series[3].TimeRange!.Value.StartUtc);
        Assert.Equal(TimeSpan.FromHours(1), rig.Series[2].TimeRange!.Value.EndUtc - rig.Series[2].TimeRange!.Value.StartUtc);
        Assert.Equal(new DateTimeOffset(2027, 10, 23, 15, 0, 0, TimeSpan.Zero), rig.Series[0].TimeRange!.Value.StartUtc);
    }

    // QA review of #8145: the two branches of ToUtc that only a shift INTO the clock change reaches. 28 March 2027 03:00 → 04:00 (the hour 03:xx does not exist),
    // 31 October 2027 04:00 → 03:00 (the hour 03:xx happens twice).
    [Fact]
    public async Task AShiftIntoTheHourThatDoesNotExist_LandsOnTheNextHour_OfThatDay()
    {
        var rig = await RigAsync(locals: [(3, 21, 2, 30), (3, 28, 2, 30)], today: new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));
        var moved = rig.Series[0].TimeRange!.Value.StartUtc.AddHours(1);   // 02:30 → 03:30 local on 21 March (UTC+2)

        await rig.Handler.HandleAsync(new UpdateScheduleSlotSeriesCommand(Edit(rig, rig.Series[0], "Hatha", start: moved)), CancellationToken.None);

        var local = TimeZoneInfo.ConvertTime(rig.Series[1].TimeRange!.Value.StartUtc, Kyiv);
        Assert.Equal(new DateTime(2027, 3, 28, 4, 30, 0), local.DateTime);   // 03:30 does not exist that morning: 04:30, UTC+3
        Assert.Equal(new DateTimeOffset(2027, 3, 28, 1, 30, 0, TimeSpan.Zero), rig.Series[1].TimeRange!.Value.StartUtc);
    }

    [Fact]
    public async Task AShiftIntoTheHourThatHappensTwice_TakesTheFirstOccurrence()
    {
        var rig = await RigAsync(locals: [(10, 24, 2, 30), (10, 31, 2, 30)], today: new DateTimeOffset(2027, 10, 1, 9, 0, 0, TimeSpan.Zero));
        var moved = rig.Series[0].TimeRange!.Value.StartUtc.AddHours(1);   // 02:30 → 03:30 local on 24 October (UTC+3)

        await rig.Handler.HandleAsync(new UpdateScheduleSlotSeriesCommand(Edit(rig, rig.Series[0], "Hatha", start: moved)), CancellationToken.None);

        // 03:30 on 31 October is at 00:30 UTC (still UTC+3) and again at 01:30 UTC (UTC+2): the earlier one.
        Assert.Equal(new DateTimeOffset(2027, 10, 31, 0, 30, 0, TimeSpan.Zero), rig.Series[1].TimeRange!.Value.StartUtc);
    }

    [Fact]
    public async Task ADayLater_ShiftsEveryFollowingClassByThatDay_KeepingTheHour()
    {
        var rig = await RigAsync();
        // Sunday 31 October 18:00 on the clock — after the 03:00 fall-back, so UTC+2: a UTC difference of 24h would have landed at 17:00.
        var sunday = new DateTimeOffset(2027, 10, 31, 16, 0, 0, TimeSpan.Zero);

        await rig.Handler.HandleAsync(new UpdateScheduleSlotSeriesCommand(Edit(rig, rig.Series[1], "Hatha", start: sunday)), CancellationToken.None);

        var localNext = TimeZoneInfo.ConvertTime(rig.Series[2].TimeRange!.Value.StartUtc, Kyiv);
        Assert.Equal(DayOfWeek.Sunday, localNext.DayOfWeek);
        Assert.Equal(18, localNext.Hour);
    }

    // One later class is taken by another class of the same hall at the new time: it is reported, the others are changed, and the edit as a whole is not undone.
    [Fact]
    public async Task ALaterClassThatClashes_IsReported_AndTheRestAreStillChanged()
    {
        var rig = await RigAsync();
        var clashStart = Saturday1800(11, 13).AddHours(1);
        await rig.Repo.AddAsync(ScheduleSlot.Create(Tenant, "Someone else", new TimeRange(clashStart, clashStart.AddHours(1)), 5, "Hatha", rig.Hall.Id), CancellationToken.None);

        var moved = rig.Series[1].TimeRange!.Value.StartUtc.AddHours(1);
        var result = await rig.Handler.HandleAsync(new UpdateScheduleSlotSeriesCommand(Edit(rig, rig.Series[1], "Hatha", start: moved)), CancellationToken.None);

        var conflict = Assert.Single(result.Conflicts);
        Assert.Equal(rig.Series[3].Id, conflict.SlotId);
        Assert.Equal("schedule.hall_unavailable", conflict.ReasonKey);
        Assert.Single(result.Changed);
        Assert.Equal(2, result.Considered);
        Assert.Equal(Saturday1800(11, 13), rig.Series[3].TimeRange!.Value.StartUtc);
        Assert.Equal(Saturday1800(11, 6).AddHours(1), rig.Series[2].TimeRange!.Value.StartUtc);
    }

    [Fact]
    public async Task WhenTheClassTheyOpenedIsRefused_NothingElseIsTouched()
    {
        var rig = await RigAsync();
        var clashStart = Saturday1800(10, 30).AddHours(1);
        await rig.Repo.AddAsync(ScheduleSlot.Create(Tenant, "Someone else", new TimeRange(clashStart, clashStart.AddHours(1)), 5, "Hatha", rig.Hall.Id), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            rig.Handler.HandleAsync(new UpdateScheduleSlotSeriesCommand(Edit(rig, rig.Series[1], "Yin", start: clashStart)), CancellationToken.None));

        Assert.Equal("schedule.hall_unavailable", ex.Message);
        Assert.All(rig.Series, s => Assert.Equal("Hatha", s.Title));
    }

    [Fact]
    public async Task AClassOfAnotherSeries_IsNeverTouched()
    {
        var rig = await RigAsync();
        var other = ScheduleSlot.Create(Tenant, "Other series", new TimeRange(Saturday1800(11, 6).AddHours(3), Saturday1800(11, 6).AddHours(4)), 10, "Hatha", rig.Hall.Id, recurrenceGroupId: Guid.NewGuid(), eventType: ScheduleEventType.Series);
        await rig.Repo.AddAsync(other, CancellationToken.None);

        await rig.Handler.HandleAsync(new UpdateScheduleSlotSeriesCommand(Edit(rig, rig.Series[0], "Yin")), CancellationToken.None);

        Assert.Equal("Other series", other.Title);
    }

    [Fact]
    public async Task AClassThatIsNotInASeries_IsRefused_NotQuietlyEditedAlone()
    {
        var rig = await RigAsync();
        var single = ScheduleSlot.Create(Tenant, "Single", new TimeRange(Saturday1800(11, 20), Saturday1800(11, 20).AddHours(1)), 10, "Hatha", rig.Hall.Id);
        await rig.Repo.AddAsync(single, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            rig.Handler.HandleAsync(new UpdateScheduleSlotSeriesCommand(Edit(rig, single, "Changed")), CancellationToken.None));

        Assert.Equal("schedule.slot_not_in_series", ex.Message);
        Assert.Equal("Single", single.Title);
    }

    // Review of #8145: a class refused AFTER the instructor was named must not keep it. The series edit goes on to the next class with the same tracked context, and a
    // half-changed refused class would be saved with it.
    [Fact]
    public async Task AClassRefusedAfterTheInstructorWasNamed_KeepsItsOwnInstructor()
    {
        var rig = await RigAsync();
        var before = rig.Series[1].InstructorId;
        var instructor = StudioInstructorId.New();

        await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Single.HandleAsync(
            Edit(rig, rig.Series[1], "Hatha") with { Capacity = 0, InstructorId = instructor }, CancellationToken.None));

        Assert.Equal(before, rig.Series[1].InstructorId);
    }
}

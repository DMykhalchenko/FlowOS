// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #7317 (found while building E3): a series is a run of classes at the same time ON THE STUDIO'S CLOCK. Counted in UTC, a weekly class created across the autumn
// clock change started an hour later (or earlier) on the wall clock from then on.
public sealed class CreateSlotSeriesDstTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    private sealed class KyivZone : IScheduleTimeZone
    {
        public TimeZoneInfo Zone => Kyiv;
    }

    private static DateTimeOffset Local(int year, int month, int day, int hour)
    {
        var local = new DateTime(year, month, day, hour, 0, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, Kyiv.GetUtcOffset(local)).ToUniversalTime();
    }

    private static async Task<IReadOnlyList<DateTime>> CreateAsync(DateTimeOffset start, RecurrenceFrequency frequency, int count)
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);
        var handler = new CreateSlotSeriesHandler(repo, halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), zone: new KyivZone());

        var created = await handler.HandleAsync(
            new CreateSlotSeriesCommand(Tenant, "Hatha", start, start.AddHours(1), 10, frequency, Discipline: "Hatha", OccurrenceCount: count, HallId: hall.Id),
            CancellationToken.None);

        return [.. created.Select(s => TimeZoneInfo.ConvertTime(s.StartUtc, Kyiv).DateTime)];
    }

    [Fact]
    public async Task AWeeklySeries_ThatCrossesTheClocksGoingBack_StaysAtTheSameLocalHour()
    {
        var locals = await CreateAsync(Local(2027, 10, 23, 18), RecurrenceFrequency.Weekly, 4);   // 23 and 30 October are UTC+3, 6 and 13 November UTC+2

        Assert.Equal([new DateTime(2027, 10, 23, 18, 0, 0), new DateTime(2027, 10, 30, 18, 0, 0), new DateTime(2027, 11, 6, 18, 0, 0), new DateTime(2027, 11, 13, 18, 0, 0)], locals);
    }

    [Fact]
    public async Task AMonthlySeries_ThatCrossesTheClocksGoingBack_StaysAtTheSameLocalHour()
    {
        var locals = await CreateAsync(Local(2027, 10, 15, 18), RecurrenceFrequency.Monthly, 3);

        Assert.Equal([new DateTime(2027, 10, 15, 18, 0, 0), new DateTime(2027, 11, 15, 18, 0, 0), new DateTime(2027, 12, 15, 18, 0, 0)], locals);
    }

    // Review of #8149: the anchor is the instant the person chose. 03:30 on 31 October 2027 happens twice; the SECOND one (01:30 UTC) must stay the first class.
    [Fact]
    public async Task TheFirstClass_IsTheAnchorExactly_EvenInTheSecondOfAnHourThatHappensTwice()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);
        var handler = new CreateSlotSeriesHandler(repo, halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository(), zone: new KyivZone());
        var secondOccurrence = new DateTimeOffset(2027, 10, 31, 1, 30, 0, TimeSpan.Zero);   // 03:30 at UTC+2, after the clocks went back

        var created = await handler.HandleAsync(
            new CreateSlotSeriesCommand(Tenant, "Hatha", secondOccurrence, secondOccurrence.AddHours(1), 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", OccurrenceCount: 2, HallId: hall.Id),
            CancellationToken.None);

        Assert.Equal(secondOccurrence, created[0].StartUtc);
        Assert.Equal(secondOccurrence.AddDays(7), created[1].StartUtc);   // 7 November 03:30 is UTC+2 as well: the same instant of day
    }

    [Fact]
    public async Task AWeeklySeries_WithNoStudioClock_IsCountedInUtc_AsBefore()
    {
        var repo = new FakeScheduleSlotRepository();
        var halls = new FakeHallRepository();
        var hall = Hall.Create(Tenant, "Studio A", 20);
        await halls.AddAsync(hall, CancellationToken.None);
        var handler = new CreateSlotSeriesHandler(repo, halls, new FakeDisciplineTaxonomyReader(), new FakeLeasedHostGrantRepository());
        var start = new DateTimeOffset(2027, 10, 23, 15, 0, 0, TimeSpan.Zero);

        var created = await handler.HandleAsync(
            new CreateSlotSeriesCommand(Tenant, "Hatha", start, start.AddHours(1), 10, RecurrenceFrequency.Weekly, Discipline: "Hatha", OccurrenceCount: 3, HallId: hall.Id),
            CancellationToken.None);

        Assert.Equal([start, start.AddDays(7), start.AddDays(14)], created.Select(s => s.StartUtc));
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>D52-B1 (#10300) — «Скасувати, якщо мало записів» against real PostgreSQL: the rule and the "checked" mark survive a round trip, and the clock's check
/// cancels the class that fell short and leaves the one that did not, each persisted.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class MinBookingsRulePersistenceTests : IClassFixture<OutboxFixture>
{
    private static readonly DateTimeOffset Start = new(2099, 5, 1, 18, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Moment = Start.AddHours(-6);

    private readonly OutboxFixture _db;

    public MinBookingsRulePersistenceTests(OutboxFixture db) => _db = db;

    private sealed class FixedCount(int count) : ISlotBookedCountReader
    {
        public Task<int> CountAsync(ScheduleSlotId slotId, CancellationToken cancellationToken) => Task.FromResult(count);
    }

    private SchedulingDbContext Db() => new(new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_db.ConnectionString).Options);

    // The hall takes one class at a time, so each class of a test is a day later.
    private static ScheduleSlot OpenClass(TenantId studio, HallId hall, MinBookingsRule? rule, int day = 0)
    {
        var slot = ScheduleSlot.Create(studio, "Yoga", new TimeRange(Start.AddDays(day), Start.AddDays(day).AddHours(1)), 8, "Hatha", hall);
        slot.SetMinBookingsRule(rule);
        slot.OpenBooking(nowUtc: Start.AddDays(-7));
        return slot;
    }

    [Fact]
    public async Task TheRule_SurvivesARoundTrip_AndAClassWithoutOneReadsNull()
    {
        var studio = TenantId.New();
        var hall = Hall.Create(studio, "Зал", 12);
        var with = OpenClass(studio, hall.Id, new MinBookingsRule(3, 12));
        var without = OpenClass(studio, hall.Id, null, day: 1);
        await using (var write = Db())
        {
            write.Halls.Add(hall);
            write.ScheduleSlots.AddRange(with, without);
            await write.SaveChangesAsync();
        }

        await using var read = Db();
        var readWith = await read.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == with.Id);
        var readWithout = await read.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == without.Id);

        Assert.Equal(new MinBookingsRule(3, 12), readWith.MinBookings);
        Assert.Null(readWith.MinBookingsCheckedAtUtc);
        Assert.Null(readWithout.MinBookings);
    }

    [Fact]
    public async Task TheReminder_SurvivesARoundTrip_AndAnOldCancelRuleReadsAsCancelWithNoReminder()
    {
        var studio = TenantId.New();
        var hall = Hall.Create(studio, "Зал", 12);
        var remind = ScheduleSlot.Create(studio, "Yoga", new TimeRange(Start, Start.AddHours(1)), 8, "Hatha", hall.Id);
        remind.ApplyLowAttendanceRule(null, 3);
        var cancel = OpenClass(studio, hall.Id, new MinBookingsRule(3, 6), day: 1);
        await using (var write = Db())
        {
            write.Halls.Add(hall);
            write.ScheduleSlots.AddRange(remind, cancel);
            await write.SaveChangesAsync();
        }

        await using var read = Db();
        var readRemind = await read.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == remind.Id);
        var readCancel = await read.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == cancel.Id);

        Assert.Equal(3, readRemind.RemindBelowCount);
        Assert.Null(readRemind.MinBookings);
        Assert.Null(readCancel.RemindBelowCount);
        Assert.Equal(new MinBookingsRule(3, 6), readCancel.MinBookings);
    }

    [Fact]
    public async Task TheCheck_CancelsTheClassThatFellShort_AndMarksTheOneThatDidNot()
    {
        var studio = TenantId.New();
        var hall = Hall.Create(studio, "Зал", 12);
        var short_ = OpenClass(studio, hall.Id, new MinBookingsRule(3, 6));
        var enough = OpenClass(studio, hall.Id, new MinBookingsRule(3, 6), day: 1);
        await using (var write = Db())
        {
            write.Halls.Add(hall);
            write.ScheduleSlots.AddRange(short_, enough);
            await write.SaveChangesAsync();
        }

        await using (var work = Db())
        {
            var repo = new ScheduleSlotRepository(work);
            Assert.Equal(MinBookingsCheckOutcome.Cancelled, await new ApplyMinBookingsRuleHandler(repo, new FixedCount(2))
                .HandleAsync(new ApplyMinBookingsRuleCommand(studio, short_.Id, Moment), CancellationToken.None));
        }

        await using (var work = Db())
        {
            var repo = new ScheduleSlotRepository(work);
            Assert.Equal(MinBookingsCheckOutcome.WentOn, await new ApplyMinBookingsRuleHandler(repo, new FixedCount(3))
                .HandleAsync(new ApplyMinBookingsRuleCommand(studio, enough.Id, Moment.AddDays(1)), CancellationToken.None));
        }

        await using var read = Db();
        var cancelled = await read.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == short_.Id);
        var open = await read.ScheduleSlots.AsNoTracking().SingleAsync(s => s.Id == enough.Id);
        Assert.Equal(ScheduleSlotStatus.Cancelled, cancelled.Status);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, open.Status);
        Assert.Equal(Moment.AddDays(1), open.MinBookingsCheckedAtUtc);
    }
}

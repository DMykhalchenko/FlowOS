// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-B1 (#10300) — the clock that cancels a class with too few bookings: dark behind its flag, looks only at open classes whose moment has come, cancels once.
public sealed class MinBookingsCancelSweeperTests
{
    private static readonly DateTimeOffset Start = new(2099, 3, 1, 18, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Moment = Start.AddHours(-3);
    private static readonly TenantId Studio = TenantId.New();

    private sealed class FixedCount(int count) : ISlotBookedCountReader
    {
        public Task<int> CountAsync(ScheduleSlotId slotId, CancellationToken cancellationToken) => Task.FromResult(count);
    }

    private static ScheduleSlot Slot(MinBookingsRule? rule)
    {
        var slot = ScheduleSlot.Create(Studio, "Yoga", new TimeRange(Start, Start.AddHours(1)), 8, "Hatha", HallId.New());
        slot.SetMinBookingsRule(rule);
        slot.OpenBooking(nowUtc: Start.AddDays(-7));
        return slot;
    }

    private static MinBookingsCancelSweeper Sweeper(ScheduleSlot slot, int booked, bool on = true)
    {
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetAllBookingOpenByDateRangeAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns([slot]);
        slots.FindAsync(slot.Id, Studio, Arg.Any<CancellationToken>()).Returns(slot);
        IReleaseFlagGate flags = on ? new OnlyReleaseFlagGate(ReleaseFlags.SchedulingMinBookingsCancel) : new OffReleaseFlagGate();
        return new MinBookingsCancelSweeper(
            slots, new ApplyMinBookingsRuleHandler(slots, new FixedCount(booked)), flags,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<MinBookingsCancelSweeper>.Instance);
    }

    [Fact]
    public async Task AtTheMoment_FewBookings_TheClassIsCancelled()
    {
        var slot = Slot(new MinBookingsRule(3, 3));

        var cancelled = await Sweeper(slot, booked: 2).SweepAsync(Moment, CancellationToken.None);

        Assert.Equal(1, cancelled);
        Assert.Equal(ScheduleSlotStatus.Cancelled, slot.Status);
    }

    [Fact]
    public async Task TheFlagOff_NothingIsCancelled()
    {
        var slot = Slot(new MinBookingsRule(3, 3));

        var cancelled = await Sweeper(slot, booked: 0, on: false).SweepAsync(Moment, CancellationToken.None);

        Assert.Equal(0, cancelled);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    [Fact]
    public async Task BeforeTheMoment_NothingIsCancelled()
    {
        var slot = Slot(new MinBookingsRule(3, 3));

        var cancelled = await Sweeper(slot, booked: 0).SweepAsync(Moment.AddMinutes(-1), CancellationToken.None);

        Assert.Equal(0, cancelled);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    [Fact]
    public async Task AClassWithoutTheRule_IsLeftAlone()
    {
        var slot = Slot(null);

        var cancelled = await Sweeper(slot, booked: 0).SweepAsync(Moment, CancellationToken.None);

        Assert.Equal(0, cancelled);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }

    [Fact]
    public async Task ASecondSweep_DoesNotCheckTheSameClassAgain()
    {
        var slot = Slot(new MinBookingsRule(3, 3));
        var sweeper = Sweeper(slot, booked: 3);

        await sweeper.SweepAsync(Moment, CancellationToken.None);
        var second = await Sweeper(slot, booked: 0).SweepAsync(Moment.AddMinutes(5), CancellationToken.None);

        Assert.Equal(0, second);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
    }
}

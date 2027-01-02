// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Adapters;
using NSubstitute;
using Xunit;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #14124 — the host's answer to Booking's «is this class one seat?».
public sealed class SlotSeatRuleTests
{
    private static readonly DateTimeOffset Start = new(2099, 1, 2, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(ScheduleEventType.Individual, true)]
    [InlineData(ScheduleEventType.Class, false)]
    public async Task OnlyAnIndividualClassIsOneSeat(ScheduleEventType type, bool oneSeat)
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(TenantId.New(), "Hatha", new TimeRange(Start, Start.AddHours(1)), 1, "Hatha", null, eventType: type);
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(slot);

        Assert.Equal(oneSeat, await new SlotSeatRule(slots).IsOneSeatAsync(new BookingSlotId(slot.Id.Value), CancellationToken.None));
    }

    [Fact]
    public async Task ASlotNobodyFindsIsNotOneSeat() =>
        Assert.False(await new SlotSeatRule(Substitute.For<IScheduleSlotRepository>()).IsOneSeatAsync(new BookingSlotId(Guid.NewGuid()), CancellationToken.None));
}

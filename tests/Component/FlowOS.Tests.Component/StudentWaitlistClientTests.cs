// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Xunit;

namespace FlowOS.Tests.Component;

// #8147 (review of #8177) — which of the classes a person waits for still deserve a row. Nothing clears a queue when its class is cancelled, so the client judges the class itself.
public sealed class StudentWaitlistClientTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 12, 0, 0, TimeSpan.Zero);

    private static ScheduleSlot Slot(TimeSpan startsIn)
    {
        var start = Now + startsIn;
        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Хатха", new TimeRange(start, start.AddHours(1)), 12, "Yin", hallId: null);
        slot.OpenBooking();
        return slot;
    }

    [Fact]
    public void AnOpenClassStillAhead_IsWorthWaitingFor() =>
        Assert.True(StudentWaitlistClient.IsStillWorthWaitingFor(Slot(TimeSpan.FromHours(3)), Now));

    [Fact]
    public void ACancelledClass_IsNot()
    {
        var slot = Slot(TimeSpan.FromHours(3));
        slot.Cancel("host.cancelled", Now);

        Assert.False(StudentWaitlistClient.IsStillWorthWaitingFor(slot, Now));
    }

    [Fact]
    public void ADraft_IsNot()
    {
        var draft = ScheduleSlot.CreateDraft(Studio, "Хатха", timeRange: new TimeRange(Now.AddHours(3), Now.AddHours(4)));

        Assert.False(StudentWaitlistClient.IsStillWorthWaitingFor(draft, Now));
    }

    [Fact]
    public void AClassThatHasBegun_IsNot() =>
        Assert.False(StudentWaitlistClient.IsStillWorthWaitingFor(Slot(TimeSpan.FromMinutes(-5)), Now));

    [Fact]
    public void ADraftWithNoTimeYet_IsNot() =>
        Assert.False(StudentWaitlistClient.IsStillWorthWaitingFor(ScheduleSlot.CreateDraft(Studio, "Хатха"), Now));
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// #12070 — a class is cancelled once: a repeated cancel changes nothing and raises nothing.
public sealed class ScheduleSlotCancelOnceTests
{
    private static readonly DateTimeOffset Now = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);

    private static ScheduleSlot CancelledClass()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Yoga", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 8, "Hatha", HallId.New());
        slot.OpenBooking();
        slot.Cancel("host", Now);
        Assert.True(Assert.Single(slot.DomainEvents.OfType<ClassCancelled>()).WasBookingOpen);
        slot.ClearDomainEvents();
        return slot;
    }

    [Fact]
    public void ASecondCancel_BeforeTheStart_RaisesNothing_AndKeepsTheFirstCancellation()
    {
        var slot = CancelledClass();
        var updatedAt = slot.UpdatedAt;

        slot.Cancel("another", Now.AddMinutes(5));

        Assert.Equal(ScheduleSlotStatus.Cancelled, slot.Status);
        Assert.Empty(slot.DomainEvents);
        Assert.Equal(updatedAt, slot.UpdatedAt);
    }

    [Fact]
    public void ASecondCancel_AfterTheStart_IsANoOp_NotARefusal()
    {
        var slot = CancelledClass();

        slot.Cancel("host", Now.AddHours(3));

        Assert.Empty(slot.DomainEvents);
    }

    [Fact]
    public void CancelFromAlarm_OnACancelledClass_RaisesNothing()
    {
        var slot = CancelledClass();

        slot.CancelFromAlarm("alarm", Now.AddMinutes(5));

        Assert.Equal(ScheduleSlotStatus.Cancelled, slot.Status);
        Assert.Empty(slot.DomainEvents);
    }
}

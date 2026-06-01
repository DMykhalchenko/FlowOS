using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

public sealed class ScheduleSlotTests
{
    [Fact]
    public void Create_WithInvalidTimeRange_ThrowsInvariantError()
    {
        var tenantId = TenantId.New();
        var invalidRange = new TimeRange(DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => ScheduleSlot.Create(tenantId, invalidRange, 10));

        Assert.Equal("schedule.slot_invalid_time_range", ex.Message);
    }

    [Fact]
    public void Create_WithValidInputs_EmitsScheduleCreated()
    {
        var tenantId = TenantId.New();
        var range = new TimeRange(DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2));

        var slot = ScheduleSlot.Create(tenantId, range, 12);

        var created = Assert.Single(slot.DomainEvents.OfType<ScheduleCreated>());
        Assert.Equal(tenantId, created.TenantId);
        Assert.Equal(12, created.Capacity);
    }

    [Fact]
    public void OpenBooking_WhenCancelled_ThrowsCancelledError()
    {
        var tenantId = TenantId.New();
        var range = new TimeRange(DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2));
        var slot = ScheduleSlot.Create(tenantId, range, 8);
        slot.Cancel("ops.cancelled");

        var ex = Assert.Throws<InvalidOperationException>(() => slot.OpenBooking());

        Assert.Equal("schedule.class_cancelled", ex.Message);
    }

    [Fact]
    public void OpenBooking_FromDraft_EmitsBookingOpened()
    {
        var tenantId = TenantId.New();
        var range = new TimeRange(DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2));
        var slot = ScheduleSlot.Create(tenantId, range, 8);

        slot.OpenBooking();

        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
        var opened = Assert.Single(slot.DomainEvents.OfType<BookingOpened>());
        Assert.Equal(tenantId, opened.TenantId);
    }
}

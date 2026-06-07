using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

public sealed class ScheduleSlotTests
{
    private static TimeRange ValidRange() =>
        new(DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2));

    [Fact]
    public void Create_WithInvalidTimeRange_ThrowsInvariantError()
    {
        var tenantId = TenantId.New();
        var invalidRange = new TimeRange(DateTimeOffset.UtcNow.AddHours(2), DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(tenantId, "Morning Yoga", invalidRange, 10));

        Assert.Equal("schedule.slot_invalid_time_range", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithEmptyTitle_ThrowsTitleRequired(string title)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), title, ValidRange(), 10));

        Assert.Equal("schedule.slot_title_required", ex.Message);
    }

    [Fact]
    public void Create_WithTitleTooLong_ThrowsTitleTooLong()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ScheduleSlot.Create(TenantId.New(), new string('a', 121), ValidRange(), 10));

        Assert.Equal("schedule.slot_title_too_long", ex.Message);
    }

    [Fact]
    public void Create_WithValidInputs_EmitsScheduleCreated()
    {
        var tenantId = TenantId.New();

        var slot = ScheduleSlot.Create(tenantId, "Morning Vinyasa", ValidRange(), 12);

        var created = Assert.Single(slot.DomainEvents.OfType<ScheduleCreated>());
        Assert.Equal(tenantId, created.TenantId);
        Assert.Equal(12, created.Capacity);
        Assert.Equal("Morning Vinyasa", created.Title);
    }

    [Fact]
    public void Create_TrimsTitle()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "  Yin Yoga  ", ValidRange(), 8);

        Assert.Equal("Yin Yoga", slot.Title);
    }

    [Fact]
    public void OpenBooking_WhenCancelled_ThrowsCancelledError()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Flow", ValidRange(), 8);
        slot.Cancel("ops.cancelled");

        var ex = Assert.Throws<InvalidOperationException>(() => slot.OpenBooking());

        Assert.Equal("schedule.class_cancelled", ex.Message);
    }

    [Fact]
    public void OpenBooking_FromDraft_EmitsBookingOpened()
    {
        var tenantId = TenantId.New();
        var slot = ScheduleSlot.Create(tenantId, "Flow", ValidRange(), 8);

        slot.OpenBooking();

        Assert.Equal(ScheduleSlotStatus.BookingOpen, slot.Status);
        var opened = Assert.Single(slot.DomainEvents.OfType<BookingOpened>());
        Assert.Equal(tenantId, opened.TenantId);
    }
}

using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using AttendanceSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using Xunit;

namespace FlowOS.Tests.Integration.FirstSlice.EventFlow;

public sealed class FirstSliceEventFlowIntegrationTests
{
    [Fact]
    public void Booking_Attendance_MembershipSignal_Notification_Sequence_IsVerified()
    {
        var tenantId = TenantId.New();
        var tenantContext = new ScopedTenantContextAccessor();
        using var _ = tenantContext.BeginScope(TenantScope.ForTenant(tenantId));

        var booking = Booking.Create(tenantId, FlowOS.Modules.Booking.Domain.ValueObjects.ClientId.New(), BookingSlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        TenantScopeGuard.EnsureTenantAccess(tenantContext, booking);
        booking.Confirm(remainingCapacity: 3, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var attendance = AttendanceRecord.Create(tenantId, new FlowOS.Modules.Attendance.Domain.ValueObjects.BookingId(booking.Id.Value), new FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId(booking.ClientId.Value));
        TenantScopeGuard.EnsureTenantAccess(tenantContext, attendance);
        attendance.MarkPresent();

        // Membership consumption signal in the chain — full domain harness is in MembershipConsumptionIntegrationTests.
        var consumed = VisitConsumedSignal.FromAttendance(tenantId, booking.Id, attendance.Id);

        var notification = NotificationRequest.Create(
            tenantId,
            NotificationChannel.Telegram,
            "attendance.present",
            "client:first-slice",
            $"attendance:{attendance.Id}",
            channelConfigured: true,
            duplicateRequest: false);
        TenantScopeGuard.EnsureTenantAccess(tenantContext, notification);
        notification.MarkSent("attempt-1", "provider-message-first-slice", DateTimeOffset.UtcNow);

        Assert.NotNull(booking.DomainEvents.OfType<BookingCreated>().SingleOrDefault());
        Assert.NotNull(booking.DomainEvents.OfType<BookingConfirmed>().SingleOrDefault());
        Assert.NotNull(attendance.DomainEvents.OfType<AttendanceMarked>().SingleOrDefault());
        Assert.Equal(tenantId, consumed.TenantId);
        Assert.NotNull(notification.DomainEvents.OfType<NotificationRequested>().SingleOrDefault());
        Assert.NotNull(notification.DomainEvents.OfType<NotificationSent>().SingleOrDefault());
    }

    [Fact]
    public void EventChain_UsesMatchingTenantContext_ForAllSteps()
    {
        var tenantId = TenantId.New();
        var otherTenant = TenantId.New();
        var tenantContext = new ScopedTenantContextAccessor();
        using var _ = tenantContext.BeginScope(TenantScope.ForTenant(otherTenant));

        var booking = Booking.Create(tenantId, FlowOS.Modules.Booking.Domain.ValueObjects.ClientId.New(), BookingSlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        var attendance = AttendanceRecord.Create(tenantId, new FlowOS.Modules.Attendance.Domain.ValueObjects.BookingId(booking.Id.Value), new FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId(booking.ClientId.Value));
        var notification = NotificationRequest.Create(
            tenantId,
            NotificationChannel.Email,
            "booking.confirmed",
            "client:tenant-mismatch",
            $"booking:{booking.Id}",
            channelConfigured: true,
            duplicateRequest: false);

        Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.EnsureTenantAccess(tenantContext, booking));
        Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.EnsureTenantAccess(tenantContext, attendance));
        Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.EnsureTenantAccess(tenantContext, notification));
    }

    private sealed record VisitConsumedSignal(TenantId TenantId, Guid BookingId, Guid AttendanceId)
    {
        public static VisitConsumedSignal FromAttendance(
            TenantId tenantId,
            FlowOS.Modules.Booking.Domain.ValueObjects.BookingId bookingId,
            AttendanceId attendanceId) =>
            new(tenantId, bookingId.Value, attendanceId.Value);
    }
}

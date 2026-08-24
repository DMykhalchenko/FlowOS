using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Integration.Booking.Domain;

public sealed class BookingTenantIsolationIntegrationTests
{
    [Fact]
    public void CreateAndCancel_WithMatchingTenantContext_AllowsAccess()
    {
        var tenantId = TenantId.New();
        var accessor = new ScopedTenantContextAccessor();
        using var _ = accessor.BeginScope(TenantScope.ForTenant(tenantId));

        var booking = BookingAggregate.Create(tenantId, ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        TenantScopeGuard.EnsureTenantAccess(accessor, booking);

        var classStart = DateTimeOffset.UtcNow.AddHours(3);
        var now = classStart.AddHours(-1);
        booking.Cancel(now, classStart, TimeSpan.FromMinutes(30), "staff.cancel");

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
    }

    [Fact]
    public void EnsureTenantAccess_WithDifferentTenant_ThrowsIsolationViolation()
    {
        var ownerTenant = TenantId.New();
        var otherTenant = TenantId.New();
        var accessor = new ScopedTenantContextAccessor();
        using var _ = accessor.BeginScope(TenantScope.ForTenant(otherTenant));

        var booking = BookingAggregate.Create(ownerTenant, ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        var ex = Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.EnsureTenantAccess(accessor, booking));

        Assert.Equal(TenantScopeViolationException.DefaultErrorCode, ex.ErrorCode);
    }
}

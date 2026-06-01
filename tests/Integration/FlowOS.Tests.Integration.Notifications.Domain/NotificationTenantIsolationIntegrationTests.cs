using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

public sealed class NotificationTenantIsolationIntegrationTests
{
    [Fact]
    public void NotificationLifecycle_WithMatchingTenantContext_AllowsAccess()
    {
        var tenantId = TenantId.New();
        var accessor = new ScopedTenantContextAccessor();
        using var _ = accessor.BeginScope(TenantScope.ForTenant(tenantId));

        var notification = NotificationRequest.Create(
            tenantId,
            NotificationChannel.Telegram,
            "booking.confirmation",
            "client:42",
            "booking:42:telegram",
            channelConfigured: true,
            duplicateRequest: false);

        TenantScopeGuard.EnsureTenantAccess(accessor, notification);

        notification.MarkFailed("attempt-1", "provider.timeout", DateTimeOffset.UtcNow, willRetry: true);
        notification.MarkSent("attempt-2", "provider-message-42", DateTimeOffset.UtcNow.AddMinutes(1));

        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
    }

    [Fact]
    public void EnsureTenantAccess_WithDifferentTenant_ThrowsIsolationViolation()
    {
        var ownerTenant = TenantId.New();
        var otherTenant = TenantId.New();
        var accessor = new ScopedTenantContextAccessor();
        using var _ = accessor.BeginScope(TenantScope.ForTenant(otherTenant));

        var notification = NotificationRequest.Create(
            ownerTenant,
            NotificationChannel.Email,
            "attendance.no_show",
            "client:1",
            "attendance:1:email",
            channelConfigured: true,
            duplicateRequest: false);

        var ex = Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.EnsureTenantAccess(accessor, notification));

        Assert.Equal(TenantScopeViolationException.DefaultErrorCode, ex.ErrorCode);
    }
}

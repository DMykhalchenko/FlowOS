using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

public sealed class NotificationRequestTests
{
    [Fact]
    public void Create_WithValidConfiguration_EmitsRequestedEvent()
    {
        var notification = NotificationRequest.Create(
            TenantId.New(),
            NotificationChannel.Telegram,
            "booking.confirmation",
            "client:42",
            "booking:42:telegram",
            channelConfigured: true,
            duplicateRequest: false);

        Assert.Equal(NotificationDeliveryStatus.Requested, notification.Status);
        Assert.Single(notification.DomainEvents.OfType<NotificationRequested>());
    }

    [Fact]
    public void Create_WhenChannelMissing_ThrowsStableErrorCode()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            NotificationRequest.Create(
                TenantId.New(),
                NotificationChannel.Email,
                "booking.confirmation",
                "client:42",
                "booking:42:email",
                channelConfigured: false,
                duplicateRequest: false));

        Assert.Equal("notification.channel_not_configured", ex.Message);
    }

    [Fact]
    public void MarkFailed_ThenRetryMarkSent_RecordsBothEventsSafely()
    {
        var notification = NotificationRequest.Create(
            TenantId.New(),
            NotificationChannel.Messenger,
            "attendance.no_show",
            "client:7",
            "attendance:7:messenger",
            channelConfigured: true,
            duplicateRequest: false);

        var failed = notification.MarkFailed("attempt-1", "provider.timeout", DateTimeOffset.UtcNow, willRetry: true);
        var sent = notification.MarkSent("attempt-2", "provider-message-123", DateTimeOffset.UtcNow.AddMinutes(1));

        Assert.True(failed);
        Assert.True(sent);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
        Assert.Equal(1, notification.RetryCount);
        Assert.Single(notification.DomainEvents.OfType<NotificationFailed>());
        Assert.Single(notification.DomainEvents.OfType<NotificationSent>());
    }

    [Fact]
    public void MarkFailed_WithSameAttemptKey_IsIdempotent()
    {
        var notification = NotificationRequest.Create(
            TenantId.New(),
            NotificationChannel.Email,
            "membership.expiring",
            "client:100",
            "membership:100:email",
            channelConfigured: true,
            duplicateRequest: false);

        var first = notification.MarkFailed("attempt-1", "provider.unavailable", DateTimeOffset.UtcNow, willRetry: true);
        var second = notification.MarkFailed("attempt-1", "provider.unavailable", DateTimeOffset.UtcNow.AddSeconds(5), willRetry: true);

        Assert.True(first);
        Assert.False(second);
        Assert.Single(notification.DomainEvents.OfType<NotificationFailed>());
    }
}

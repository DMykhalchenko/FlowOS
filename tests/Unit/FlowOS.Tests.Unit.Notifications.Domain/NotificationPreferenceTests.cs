using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

public sealed class NotificationPreferenceTests
{
    [Fact]
    public void Create_OptOut_EmitsPreferenceUpdatedEvent()
    {
        var preference = NotificationPreference.Create(
            TenantId.New(), "client:1", "booking.confirmation",
            NotificationChannel.Email, isEnabled: false, isMandatory: false);

        Assert.False(preference.IsEnabled);
        Assert.Single(preference.DomainEvents.OfType<NotificationPreferenceUpdated>());
    }

    [Fact]
    public void Create_OptIn_EmitsPreferenceUpdatedEvent()
    {
        var preference = NotificationPreference.Create(
            TenantId.New(), "client:1", "booking.confirmation",
            NotificationChannel.Telegram, isEnabled: true, isMandatory: false);

        Assert.True(preference.IsEnabled);
        Assert.Single(preference.DomainEvents.OfType<NotificationPreferenceUpdated>());
    }

    [Fact]
    public void Create_MandatoryTypeOptOut_ThrowsStableErrorCode()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            NotificationPreference.Create(
                TenantId.New(), "client:1", "payment.receipt",
                NotificationChannel.Email, isEnabled: false, isMandatory: true));

        Assert.Equal("notification.preference_update_denied", ex.Message);
    }

    [Fact]
    public void SetPreference_ToggleOffAndBack_EmitsEventsEachTime()
    {
        var preference = NotificationPreference.Create(
            TenantId.New(), "client:1", "booking.reminder",
            NotificationChannel.Telegram, isEnabled: true, isMandatory: false);

        preference.SetPreference(isEnabled: false, isMandatory: false);
        preference.SetPreference(isEnabled: true, isMandatory: false);

        Assert.True(preference.IsEnabled);
        Assert.Equal(3, preference.DomainEvents.OfType<NotificationPreferenceUpdated>().Count());
    }

    [Fact]
    public void SetPreference_MandatoryTypeOptOut_ThrowsStableErrorCode()
    {
        var preference = NotificationPreference.Create(
            TenantId.New(), "client:1", "payment.receipt",
            NotificationChannel.Email, isEnabled: true, isMandatory: true);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            preference.SetPreference(isEnabled: false, isMandatory: true));

        Assert.Equal("notification.preference_update_denied", ex.Message);
    }
}

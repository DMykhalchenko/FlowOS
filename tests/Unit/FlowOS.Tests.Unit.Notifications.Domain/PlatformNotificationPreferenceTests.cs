// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// Audit #8612, Stage 4 — the platform-scoped twin of NotificationPreferenceTests. AGGREGATE ONLY: the guard fires when it is TOLD the type is
// mandatory. That no production caller tells it (AUD-NOTI-002) is a handler defect, tracked in its own issue and reproduced in the
// Application project on fix/notifications-repro-tests-8612.
public sealed class PlatformNotificationPreferenceTests
{
    private static readonly PlatformActorId Actor = new(Guid.Parse("11111111-2222-4333-8444-555555555555"));

    [Fact]
    public void Create_OptOut_EmitsPreferenceUpdatedEvent_ForThePerson()
    {
        var preference = PlatformNotificationPreference.Create(
            Actor, "booking.host_notified", NotificationChannel.Email, isEnabled: false, isMandatory: false);

        Assert.False(preference.IsEnabled);
        Assert.Equal(Actor, preference.ActorId);
        var updated = Assert.Single(preference.DomainEvents.OfType<PlatformNotificationPreferenceUpdated>());
        Assert.Equal(Actor, updated.ActorId);
        Assert.Equal("booking.host_notified", updated.NotificationType);
        Assert.Equal(NotificationChannel.Email, updated.Channel);
        Assert.False(updated.IsEnabled);
    }

    [Fact]
    public void Create_MandatoryTypeOptOut_ThrowsStableErrorCode()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PlatformNotificationPreference.Create(
            Actor, "booking.confirmed", NotificationChannel.Email, isEnabled: false, isMandatory: true));

        Assert.Equal("notification.preference_update_denied", ex.Message);
    }

    [Fact]
    public void Create_MandatoryTypeOptIn_IsAccepted()
    {
        var preference = PlatformNotificationPreference.Create(
            Actor, "booking.confirmed", NotificationChannel.Email, isEnabled: true, isMandatory: true);

        Assert.True(preference.IsEnabled);
    }

    [Fact]
    public void SetPreference_MandatoryTypeOptOut_ThrowsStableErrorCode_AndKeepsTheStoredValue()
    {
        var preference = PlatformNotificationPreference.Create(
            Actor, "booking.confirmed", NotificationChannel.Email, isEnabled: true, isMandatory: true);
        preference.ClearDomainEvents();

        var ex = Assert.Throws<InvalidOperationException>(() => preference.SetPreference(isEnabled: false, isMandatory: true));

        Assert.Equal("notification.preference_update_denied", ex.Message);
        Assert.True(preference.IsEnabled);
        Assert.Empty(preference.DomainEvents);
    }

    [Fact]
    public void SetPreference_ToggleOffAndBack_EmitsAnEventEachTime()
    {
        var preference = PlatformNotificationPreference.Create(
            Actor, "booking.host_notified", NotificationChannel.Email, isEnabled: true, isMandatory: false);
        preference.ClearDomainEvents();

        preference.SetPreference(isEnabled: false, isMandatory: false);
        preference.SetPreference(isEnabled: true, isMandatory: false);

        var events = preference.DomainEvents.OfType<PlatformNotificationPreferenceUpdated>().ToArray();
        Assert.Equal([false, true], events.Select(e => e.IsEnabled));
        Assert.True(preference.IsEnabled);
    }
}

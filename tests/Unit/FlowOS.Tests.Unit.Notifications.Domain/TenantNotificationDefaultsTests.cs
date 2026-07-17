using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// #2863 — the tenant defaults enforce the non-overridable taxonomy rules themselves rather than trusting the
// caller: Transactional is always-on, Marketing stays opt-in (never defaulted on), and only Operational
// follows the studio's switch. #2895 adds the per-channel default axis: which channels are on by default,
// separate from the category switch, and never consulted for Transactional. These tests pin all of that,
// plus the event on every write.
public sealed class TenantNotificationDefaultsTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static NotificationClassification Of(NotificationCategory category) =>
        new(category, NotificationPriority.Normal);

    private static TenantNotificationDefaults Create(
        bool operational = true, bool email = true, bool telegram = true) =>
        TenantNotificationDefaults.Create(Tenant, operational, email, telegram);

    [Fact]
    public void IsEnabledByDefault_Transactional_IsAlwaysTrue_EvenWithOperationalOff()
    {
        var defaults = Create(operational: false);

        Assert.True(defaults.IsEnabledByDefault(Of(NotificationCategory.Transactional)));
    }

    [Fact]
    public void IsEnabledByDefault_Marketing_IsAlwaysFalse_EvenWithOperationalOn()
    {
        var defaults = Create(operational: true);

        Assert.False(defaults.IsEnabledByDefault(Of(NotificationCategory.Marketing)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IsEnabledByDefault_Operational_FollowsTheStudioSwitch(bool operationalEnabled)
    {
        var defaults = Create(operational: operationalEnabled);

        Assert.Equal(operationalEnabled, defaults.IsEnabledByDefault(Of(NotificationCategory.Operational)));
    }

    [Theory]
    [InlineData(NotificationChannel.Email, true, true)]
    [InlineData(NotificationChannel.Email, false, false)]
    [InlineData(NotificationChannel.Telegram, true, true)]
    [InlineData(NotificationChannel.Telegram, false, false)]
    public void IsChannelEnabledByDefault_FollowsThePerChannelSwitch(
        NotificationChannel channel, bool switchOn, bool expected)
    {
        var defaults = channel == NotificationChannel.Email
            ? Create(email: switchOn)
            : Create(telegram: switchOn);

        Assert.Equal(expected, defaults.IsChannelEnabledByDefault(channel));
    }

    [Fact]
    public void IsChannelEnabledByDefault_Messenger_IsAlwaysOn_NotAStudioControlledChannel()
    {
        // A studio only toggles Email/Telegram; a channel outside that set stays on by default (the prior
        // behaviour), so muting Email+Telegram never accidentally mutes Messenger too.
        var defaults = Create(email: false, telegram: false);

        Assert.True(defaults.IsChannelEnabledByDefault(NotificationChannel.Messenger));
    }

    [Fact]
    public void Create_RaisesUpdatedEvent_WithAllAxes()
    {
        var defaults = Create(operational: false, email: false, telegram: true);

        var updated = Assert.IsType<TenantNotificationDefaultsUpdated>(Assert.Single(defaults.DomainEvents));
        Assert.Equal(Tenant, updated.TenantId);
        Assert.False(updated.OperationalEnabled);
        Assert.False(updated.EmailEnabledByDefault);
        Assert.True(updated.TelegramEnabledByDefault);
    }

    [Fact]
    public void Update_SetsEveryAxis_AndRaisesOneEvent()
    {
        var defaults = Create(operational: true, email: true, telegram: true);
        defaults.ClearDomainEvents();

        defaults.Update(operationalEnabled: false, emailEnabledByDefault: false, telegramEnabledByDefault: true);

        Assert.False(defaults.OperationalEnabled);
        Assert.False(defaults.EmailEnabledByDefault);
        Assert.True(defaults.TelegramEnabledByDefault);
        var updated = Assert.IsType<TenantNotificationDefaultsUpdated>(Assert.Single(defaults.DomainEvents));
        Assert.False(updated.OperationalEnabled);
        Assert.False(updated.EmailEnabledByDefault);
        Assert.True(updated.TelegramEnabledByDefault);
    }

    // #2896 — the default quiet-hours window.
    private const string Kyiv = "Europe/Kyiv";

    [Fact]
    public void DefaultQuietHoursWindow_IsNull_WhenDisabled()
    {
        // A fresh aggregate has quiet hours off, so it defers nothing on the tenant's behalf.
        Assert.Null(Create().DefaultQuietHoursWindow);
    }

    [Fact]
    public void SetDefaultQuietHours_Enabled_ExposesTheWindow_AndRaisesEvent()
    {
        var defaults = Create();
        defaults.ClearDomainEvents();

        defaults.SetDefaultQuietHours(enabled: true, new TimeOnly(22, 0), new TimeOnly(7, 0), Kyiv);

        var window = defaults.DefaultQuietHoursWindow;
        Assert.NotNull(window);
        Assert.Equal(new TimeOnly(22, 0), window!.Value.Start);
        Assert.Equal(new TimeOnly(7, 0), window.Value.End);
        Assert.Equal(Kyiv, window.Value.TimeZoneId);
        var evt = Assert.IsType<TenantDefaultQuietHoursUpdated>(Assert.Single(defaults.DomainEvents));
        Assert.True(evt.Enabled);
        Assert.Equal(Kyiv, evt.TimeZoneId);
    }

    [Fact]
    public void SetDefaultQuietHours_Disabled_KeepsThePartsButExposesNoWindow()
    {
        var defaults = Create();

        defaults.SetDefaultQuietHours(enabled: false, new TimeOnly(23, 0), new TimeOnly(6, 0), Kyiv);

        Assert.Null(defaults.DefaultQuietHoursWindow);          // off → nothing to defer on
        Assert.Equal(new TimeOnly(23, 0), defaults.QuietHoursStart);  // parts kept, meaningful on re-enable
        Assert.Equal(Kyiv, defaults.QuietHoursTimeZoneId);
    }

    [Fact]
    public void SetDefaultQuietHours_EmptyWindow_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => Create().SetDefaultQuietHours(enabled: true, new TimeOnly(8, 0), new TimeOnly(8, 0), Kyiv));

        Assert.Equal("notification.quiet_hours_empty_window", ex.Message);
    }
}

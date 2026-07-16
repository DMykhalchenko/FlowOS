using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// #2863 — the tenant defaults enforce the non-overridable taxonomy rules themselves rather than trusting the
// caller: Transactional is always-on, Marketing stays opt-in (never defaulted on), and only Operational
// follows the studio's switch. These tests pin exactly those, plus the event on every write.
public sealed class TenantNotificationDefaultsTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static NotificationClassification Of(NotificationCategory category) =>
        new(category, NotificationPriority.Normal);

    [Fact]
    public void IsEnabledByDefault_Transactional_IsAlwaysTrue_EvenWithOperationalOff()
    {
        var defaults = TenantNotificationDefaults.Create(Tenant, operationalEnabled: false);

        Assert.True(defaults.IsEnabledByDefault(Of(NotificationCategory.Transactional)));
    }

    [Fact]
    public void IsEnabledByDefault_Marketing_IsAlwaysFalse_EvenWithOperationalOn()
    {
        var defaults = TenantNotificationDefaults.Create(Tenant, operationalEnabled: true);

        Assert.False(defaults.IsEnabledByDefault(Of(NotificationCategory.Marketing)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IsEnabledByDefault_Operational_FollowsTheStudioSwitch(bool operationalEnabled)
    {
        var defaults = TenantNotificationDefaults.Create(Tenant, operationalEnabled);

        Assert.Equal(operationalEnabled, defaults.IsEnabledByDefault(Of(NotificationCategory.Operational)));
    }

    [Fact]
    public void Create_RaisesUpdatedEvent()
    {
        var defaults = TenantNotificationDefaults.Create(Tenant, operationalEnabled: false);

        var evt = Assert.Single(defaults.DomainEvents);
        var updated = Assert.IsType<TenantNotificationDefaultsUpdated>(evt);
        Assert.Equal(Tenant, updated.TenantId);
        Assert.False(updated.OperationalEnabled);
    }

    [Fact]
    public void SetOperationalEnabled_UpdatesTheFlag_AndRaisesEvent()
    {
        var defaults = TenantNotificationDefaults.Create(Tenant, operationalEnabled: true);
        defaults.ClearDomainEvents();

        defaults.SetOperationalEnabled(false);

        Assert.False(defaults.OperationalEnabled);
        var updated = Assert.IsType<TenantNotificationDefaultsUpdated>(Assert.Single(defaults.DomainEvents));
        Assert.False(updated.OperationalEnabled);
    }
}

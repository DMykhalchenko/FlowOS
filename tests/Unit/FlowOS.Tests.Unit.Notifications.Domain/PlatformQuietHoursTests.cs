// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// Audit #8612, Stage 4 — the PlatformQuietHours aggregate itself. QuietHoursTests covers the window value object and the deferral policy;
// until now the aggregate appeared only as a fixture in handler tests.
public sealed class PlatformQuietHoursTests
{
    private static readonly PlatformActorId Actor = new(Guid.Parse("22222222-3333-4444-8555-666666666666"));
    private static readonly TimeOnly Ten = new(22, 0);
    private static readonly TimeOnly Seven = new(7, 0);

    [Fact]
    public void Create_Enabled_ExposesTheWindow_AndRaisesTheEvent()
    {
        var quietHours = PlatformQuietHours.Create(Actor, isEnabled: true, Ten, Seven, "Europe/Kyiv");

        var window = quietHours.ActiveWindow;
        Assert.NotNull(window);
        Assert.Equal(Ten, window.Value.Start);
        Assert.Equal(Seven, window.Value.End);
        Assert.Equal("Europe/Kyiv", window.Value.TimeZoneId);
        var updated = Assert.Single(quietHours.DomainEvents.OfType<PlatformQuietHoursUpdated>());
        Assert.Equal(Actor, updated.ActorId);
        Assert.True(updated.IsEnabled);
    }

    [Fact]
    public void Create_Disabled_KeepsThePartsButExposesNoWindow()
    {
        var quietHours = PlatformQuietHours.Create(Actor, isEnabled: false, Ten, Seven, "UTC");

        Assert.Null(quietHours.ActiveWindow);
        Assert.Equal(Ten, quietHours.Start);
        Assert.Equal(Seven, quietHours.End);
    }

    [Fact]
    public void Create_WithAnUnknownTimeZone_ThrowsStableErrorCode_EvenWhenDisabled()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => PlatformQuietHours.Create(Actor, isEnabled: false, Ten, Seven, "Mars/Olympus_Mons"));

        Assert.Equal("notification.quiet_hours_invalid_timezone", ex.Message);
    }

    [Fact]
    public void Create_WithAnEmptyWindow_ThrowsStableErrorCode()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => PlatformQuietHours.Create(Actor, isEnabled: true, Ten, Ten, "UTC"));

        Assert.Equal("notification.quiet_hours_empty_window", ex.Message);
    }

    [Fact]
    public void Set_ReplacesTheWindow_AndRaisesAnEvent()
    {
        var quietHours = PlatformQuietHours.Create(Actor, isEnabled: true, Ten, Seven, "UTC");
        quietHours.ClearDomainEvents();

        quietHours.Set(isEnabled: false, new TimeOnly(23, 0), new TimeOnly(6, 30), "Europe/Kyiv");

        Assert.False(quietHours.IsEnabled);
        Assert.Equal(new TimeOnly(23, 0), quietHours.Start);
        Assert.Equal(new TimeOnly(6, 30), quietHours.End);
        Assert.Equal("Europe/Kyiv", quietHours.TimeZoneId);
        Assert.Single(quietHours.DomainEvents.OfType<PlatformQuietHoursUpdated>());
    }

    [Fact]
    public void Set_WithAnInvalidWindow_ThrowsStableErrorCode_AndChangesNothing()
    {
        var quietHours = PlatformQuietHours.Create(Actor, isEnabled: true, Ten, Seven, "UTC");
        quietHours.ClearDomainEvents();

        var ex = Assert.Throws<InvalidOperationException>(
            () => quietHours.Set(isEnabled: false, new TimeOnly(8, 0), new TimeOnly(8, 0), "Europe/Kyiv"));

        Assert.Equal("notification.quiet_hours_empty_window", ex.Message);
        Assert.True(quietHours.IsEnabled);
        Assert.Equal(Ten, quietHours.Start);
        Assert.Equal(Seven, quietHours.End);
        Assert.Equal("UTC", quietHours.TimeZoneId);
        Assert.Empty(quietHours.DomainEvents);
    }
}

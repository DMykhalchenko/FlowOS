// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using NSubstitute;

namespace FlowOS.Tests.Component;

// DEC-336 D42-C2 (#7622): an e-mail that is not mandatory is off until the person switches it on. A test whose subject is what a handler
// REQUESTS (not whether the person wants it) hands the real delivery gate a person who has switched every channel on, so the gate stays the real one.
internal static class ExplicitEmailOptIn
{
    public static INotificationPreferenceRepository Preferences()
    {
        var preferences = Substitute.For<INotificationPreferenceRepository>();
        preferences.FindAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult<NotificationPreference?>(NotificationPreference.Create(
                ci.ArgAt<TenantId>(0), ci.ArgAt<string>(1), ci.ArgAt<string>(2), ci.ArgAt<NotificationChannel>(3), isEnabled: true, isMandatory: false)));
        return preferences;
    }

    public static IPlatformNotificationPreferenceRepository PlatformPreferences()
    {
        var preferences = Substitute.For<IPlatformNotificationPreferenceRepository>();
        preferences.FindAsync(Arg.Any<PlatformActorId>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult<PlatformNotificationPreference?>(PlatformNotificationPreference.Create(
                ci.ArgAt<PlatformActorId>(0), ci.ArgAt<string>(1), ci.ArgAt<NotificationChannel>(2), isEnabled: true, isMandatory: false)));
        return preferences;
    }
}

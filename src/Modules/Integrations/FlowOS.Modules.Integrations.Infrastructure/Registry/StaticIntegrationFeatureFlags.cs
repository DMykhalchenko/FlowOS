// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.Registry;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Infrastructure.Registry;

/// <summary>
/// Static feature flag implementation for M1 baseline.
/// Enables Google SocialLogin/CalendarSync/BusinessProfile (the last one is hidden in the UI behind Release.Integrations.GoogleBusinessProfile, #10258) and Meta SocialLogin/Messaging by default.
/// Replace with configuration-backed implementation when dynamic flags are required.
/// </summary>
public sealed class StaticIntegrationFeatureFlags : IIntegrationFeatureFlags
{
    private static readonly HashSet<ExternalProvider> EnabledProviders =
    [
        ExternalProvider.Google,
        ExternalProvider.Meta,
    ];

    private static readonly HashSet<(ExternalProvider, ExternalCapability)> EnabledCapabilities =
    [
        (ExternalProvider.Google, ExternalCapability.SocialLogin),
        (ExternalProvider.Google, ExternalCapability.CalendarSync),
        (ExternalProvider.Google, ExternalCapability.BusinessProfile),
        (ExternalProvider.Meta, ExternalCapability.SocialLogin),
        (ExternalProvider.Meta, ExternalCapability.Messaging),
    ];

    public bool IsProviderEnabled(ExternalProvider provider)
        => EnabledProviders.Contains(provider);

    public bool IsCapabilityEnabled(ExternalProvider provider, ExternalCapability capability)
        => EnabledCapabilities.Contains((provider, capability));
}

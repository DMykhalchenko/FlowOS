// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;

namespace FlowOS.Modules.Integrations.Application.Registry;

public sealed class ProviderCapabilityRegistry : IProviderCapabilityRegistry
{
    private readonly IIntegrationFeatureFlags _featureFlags;

    public ProviderCapabilityRegistry(IIntegrationFeatureFlags featureFlags)
    {
        _featureFlags = featureFlags;
    }

    public IReadOnlyList<ExternalProvider> GetEnabledProviders()
        => Enum.GetValues<ExternalProvider>()
               .Where(p => _featureFlags.IsProviderEnabled(p))
               .ToArray();

    public IReadOnlyList<ExternalCapability> GetEnabledCapabilities(ExternalProvider provider)
        => Enum.GetValues<ExternalCapability>()
               .Where(c => IntegrationErrors.IsCapabilityAllowed(provider, c) && _featureFlags.IsCapabilityEnabled(provider, c))
               .ToArray();

    public bool IsCapabilityEnabled(ExternalProvider provider, ExternalCapability capability)
        => IntegrationErrors.IsCapabilityAllowed(provider, capability)
           && _featureFlags.IsCapabilityEnabled(provider, capability);
}

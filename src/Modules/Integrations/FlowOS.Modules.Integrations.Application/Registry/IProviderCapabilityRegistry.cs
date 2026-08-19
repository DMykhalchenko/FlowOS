// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Application.Registry;

public interface IProviderCapabilityRegistry
{
    IReadOnlyList<ExternalProvider> GetEnabledProviders();
    IReadOnlyList<ExternalCapability> GetEnabledCapabilities(ExternalProvider provider);
    bool IsCapabilityEnabled(ExternalProvider provider, ExternalCapability capability);
}

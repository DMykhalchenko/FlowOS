// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Registry;

// #2874 — mirrors Integrations' ProviderCapabilityRegistry: enumerate the provider enum and keep only the
// ones the feature flags turn on, in declared order. Pure over the flags, so it is trivially unit-testable.
public sealed class PaymentProviderRegistry : IPaymentProviderRegistry
{
    private readonly IPaymentFeatureFlags _featureFlags;

    public PaymentProviderRegistry(IPaymentFeatureFlags featureFlags)
    {
        _featureFlags = featureFlags;
    }

    public IReadOnlyList<PaymentProvider> GetEnabledProviders()
        => Enum.GetValues<PaymentProvider>()
               .Where(_featureFlags.IsProviderEnabled)
               .ToArray();

    public bool IsProviderEnabled(PaymentProvider provider)
        => _featureFlags.IsProviderEnabled(provider);
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Registry;

// #2874 — the single source of truth for which payment providers are active on the platform, converging
// Payments onto the same registry pattern Integrations uses (IProviderCapabilityRegistry). Replaces the
// hardcoded `PaymentProvider[]` array that PaymentsSettingsBody carried, so enabling/disabling a provider is
// a config change (IPaymentFeatureFlags), not a code edit in a Web component.
public interface IPaymentProviderRegistry
{
    // The providers a studio may connect, in the enum's declared order. Driven by IPaymentFeatureFlags.
    IReadOnlyList<PaymentProvider> GetEnabledProviders();

    bool IsProviderEnabled(PaymentProvider provider);
}

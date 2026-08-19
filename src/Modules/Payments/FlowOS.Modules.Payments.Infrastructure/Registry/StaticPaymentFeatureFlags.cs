// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Registry;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Infrastructure.Registry;

/// <summary>
/// #2874 — static feature-flag baseline, mirroring StaticIntegrationFeatureFlags. Enables exactly the three
/// providers PaymentsSettingsBody used to hardcode (Monobank, LiqPay, PrivatBankTerminal), so this change is
/// behaviour-preserving: it moves the list off the Web component into config-shaped code without turning any
/// provider on or off. Replace with a configuration-backed implementation when dynamic flags are required.
/// </summary>
public sealed class StaticPaymentFeatureFlags : IPaymentFeatureFlags
{
    private static readonly HashSet<PaymentProvider> EnabledProviders =
    [
        PaymentProvider.Monobank,
        PaymentProvider.LiqPay,
        PaymentProvider.PrivatBankTerminal,
    ];

    public bool IsProviderEnabled(PaymentProvider provider)
        => EnabledProviders.Contains(provider);
}

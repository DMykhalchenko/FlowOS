// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Registry;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Configuration;

namespace FlowOS.Modules.Payments.Infrastructure.Registry;

/// <summary>
/// #2874 — static feature-flag baseline, mirroring StaticIntegrationFeatureFlags. Enables the providers
/// PaymentsSettingsBody used to hardcode (Monobank, LiqPay, PrivatBankTerminal), so the list lives in
/// config-shaped code rather than in a Web component. Replace with a configuration-backed implementation
/// when dynamic flags are required.
/// </summary>
public sealed class StaticPaymentFeatureFlags : IPaymentFeatureFlags
{
    // #6406 — monobank issues its Tap-to-Phone integrator id to FlowOS (the integrator), not to a studio, and
    // no charge deeplink can be built without it. Until the platform holds one, a studio that connected its
    // terminal would own a connection that can never take a payment, so the provider stays off entirely.
    public const string MonobankTerminalIntegratorIdKey = "MonobankTerminal:IntegratorId";

    private static readonly HashSet<PaymentProvider> EnabledProviders =
    [
        PaymentProvider.Monobank,
        PaymentProvider.LiqPay,
        PaymentProvider.PrivatBankTerminal,
    ];

    private readonly bool _monobankTerminalEnabled;

    public StaticPaymentFeatureFlags(IConfiguration configuration)
    {
        _monobankTerminalEnabled = !string.IsNullOrWhiteSpace(configuration[MonobankTerminalIntegratorIdKey]);
    }

    public bool IsProviderEnabled(PaymentProvider provider) => provider switch
    {
        PaymentProvider.MonobankTerminal => _monobankTerminalEnabled,
        _ => EnabledProviders.Contains(provider),
    };
}

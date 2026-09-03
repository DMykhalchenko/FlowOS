// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Infrastructure.Billing;

/// <summary>
/// The acquirer names <c>PlatformBilling:Provider</c> accepts (#5031), compared case-insensitively. A name
/// absent from here refuses to boot — see <see cref="PlatformBillingProviderServiceCollectionExtensions"/>.
/// </summary>
public static class PlatformBillingProviders
{
    public const string LiqPay = "liqpay";
}

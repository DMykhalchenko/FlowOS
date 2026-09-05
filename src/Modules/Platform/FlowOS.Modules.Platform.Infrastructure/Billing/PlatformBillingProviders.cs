// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Infrastructure.Billing;

/// <summary>
/// The acquirer names <c>PlatformBilling:Provider</c> accepts (#5031), compared case-insensitively. A name
/// absent from here refuses to boot — see <see cref="PlatformBillingProviderServiceCollectionExtensions"/>.
/// </summary>
public static class PlatformBillingProviders
{
    public const string LiqPay = "liqpay";

    // #5162 — the owner ruled 2026-09-05 that LiqPay does not take platform payments; this is the
    // acquirer that does. The name is what `PlatformBilling:Provider` is set to, matched
    // case-insensitively by the selection.
    public const string Monobank = "monobank";
}

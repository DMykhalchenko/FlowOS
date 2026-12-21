// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Infrastructure.Billing;
using FlowOS.Web.Presentation;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Platform;

internal sealed class PublicChromeSettingsProvider(
    IConfiguration configuration,
    IOptions<PlatformBillingOptions> billing,
    IOptions<PublicSocialLinksOptions> social) : IPublicChromeSettings
{
    public PublicChromeSettings Get() => new(
        !string.IsNullOrWhiteSpace(configuration["Analytics:Gtm:ContainerId"]),
        string.Equals(billing.Value.Provider, PlatformBillingProviders.LiqPay, StringComparison.OrdinalIgnoreCase),
        social.Value.Configured);
}

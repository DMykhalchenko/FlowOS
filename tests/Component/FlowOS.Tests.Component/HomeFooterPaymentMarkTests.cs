// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Infrastructure.Billing;
using FlowOS.Web.Components.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

// #5194 — the footer's acquirer trust mark was literal LiqPay markup that never read
// PlatformBilling:Provider (ADR-0020), so a stand billing through Monobank kept showing LiqPay's mark:
// a false claim. No Monobank brand asset exists yet (owner's/legal's call, ADR-0020), so the fix is to
// show nothing rather than something false, gated on the resolved acquirer.
public sealed class HomeFooterPaymentMarkTests : FlowOSTestContext
{
    [Fact]
    public void LiqPayConfigured_ShowsTheLiqPayMark()
    {
        WireUp(PlatformBillingProviders.LiqPay);

        var cut = Render<Home>();

        Assert.Single(cut.FindAll(".lp-footer-marks"));
        Assert.Contains("https://www.liqpay.ua", cut.Markup);
    }

    [Fact]
    public void MonobankConfigured_ShowsNoMark_RatherThanTheStaleLiqPayOne()
    {
        WireUp(PlatformBillingProviders.Monobank);

        var cut = Render<Home>();

        Assert.Empty(cut.FindAll(".lp-footer-marks"));
        Assert.DoesNotContain("liqpay", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    private void WireUp(string provider) =>
        Services.AddSingleton<IOptions<PlatformBillingOptions>>(
            Options.Create(new PlatformBillingOptions { Provider = provider }));
}

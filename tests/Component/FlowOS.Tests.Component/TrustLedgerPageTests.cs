using FlowOS.Web.Components.Pages.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #2323 — /practitioner/trust folds into the practitioner Settings ring as a new «Довіра» category
// (TrustLedgerSettingsBody), mirroring the #1890 PracticeSettingsBody precedent. This route survives
// only as a deep-link fallback into the settings ring.
public sealed class TrustLedgerPageTests : FlowOSTestContext
{
    [Fact]
    public void TrustLedgerPage_RedirectsToSettingsTrustCategory()
    {
        var cut = Render<TrustLedgerPage>();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/practitioner/settings?active=trust", nav.Uri);
    }
}

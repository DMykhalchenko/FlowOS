using FlowOS.Web.Components.Pages.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #6948 (reversing #2323) — the ledger is a private cell of the Teacher feed ring, not a settings
// category. /practitioner/trust survives only as a permanent redirect to that cell.
public sealed class TrustLedgerPageTests : FlowOSTestContext
{
    [Fact]
    public void TrustLedgerPage_RedirectsToThePrivateTrustCell()
    {
        var cut = Render<TrustLedgerPage>();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/me/feed?group=trust", nav.Uri);
    }
}

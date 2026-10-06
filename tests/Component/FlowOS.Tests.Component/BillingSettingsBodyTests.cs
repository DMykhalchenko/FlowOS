using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Billing;
using FlowOS.Web.Components.Shared.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #6953 — the merged «Білінг» body. Guards the merge's load-bearing facts: it hosts BOTH the
// «Підписка» (SubscriptionSettingsBody) and «Платіжна система» (PaymentsSettingsBody) sections in one
// category (the "nothing lost" bar, at the composition level — the two bodies' own fields are guarded by
// their own test files), and it carries a PERSISTENT tariffs link that points at a page the subject can
// open (studio → the Host-only plan page, independent teacher → public /pricing). Assertions key on the
// invariant (English) resx values, matching the peer settings-body tests' culture.
//
// ISigningClient is the one dependency the base context does not provide (SubscriptionSettingsBody injects
// it); everything else both bodies need is in FlowOSTestContext. A no-op substitute = no signing requests,
// so the documents section is simply absent, which is all this body-level test needs.
public sealed class BillingSettingsBodyTests : FlowOSTestContext
{
    public BillingSettingsBodyTests()
    {
        Services.AddSingleton(Substitute.For<ISigningClient>());
    }

    [Fact]
    public void Renders_Both_Sections_And_The_Tariffs_Link()
    {
        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var labels = cut.FindAll(".fac-label").Select(n => n.TextContent).ToList();
            Assert.Contains("Subscription", labels);
            Assert.Contains("Payment system", labels);

            // The persistent tariffs link exists regardless of plan state (distinct from the
            // conditional «Unlock Pro» rows the two bodies render for themselves).
            Assert.Contains("Plans and pricing", cut.Markup);
        });
    }

    [Theory]
    [InlineData(false, "/pricing")]
    [InlineData(true, "/admin/settings/billing/plans")]
    public void Tariffs_Link_Points_To_A_Page_The_Subject_Can_Open(bool studio, string expectedHref)
    {
        var cut = RenderBody(studio ? new TenantId(Guid.NewGuid()) : null);

        cut.WaitForAssertion(() =>
        {
            var tariffs = cut.FindAll("a.asr").Single(a => a.TextContent.Contains("Plans and pricing"));
            Assert.Equal(expectedHref, tariffs.GetAttribute("href"));
        });
    }

    [Fact]
    public void Independent_Teacher_Has_No_Studio_Only_Payment_Groups()
    {
        // The persona split is forwarded verbatim: with no Tenant, PaymentsSettingsBody renders only the
        // provider rails — the studio-only fiscal receipt-email / час-оплати / пробне groups are absent.
        var cut = RenderBody(tenant: null);

        cut.WaitForAssertion(() =>
            Assert.Empty(cut.FindAll("[name='billing-contact-email']")));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody(TenantId? tenant = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Practitioner"),
            new Claim("platform_actor_id", Guid.NewGuid().ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<BillingSettingsBody>(child => child.Add(c => c.Tenant, tenant)));
    }
}

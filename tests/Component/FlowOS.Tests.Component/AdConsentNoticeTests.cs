// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Integrations;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #13976 — the notice of a Meta ad: only a visitor who came by one is asked, and nothing is kept without «Дозволити».
public sealed class AdConsentNoticeTests : FlowOSTestContext
{
    private static readonly AdPage Page = new AdPage.Space("breath");
    private static readonly Guid Visitor = Guid.NewGuid();

    private readonly FakeAdConsentClient _consent = new() { Ask = new AdConsentAsk("space:1", "Простір Дихання") };
    private readonly BunitJSModuleInterop _module;

    public AdConsentNoticeTests()
    {
        Services.AddSingleton<IAdConsentClient>(_consent);
        _module = JSInterop.SetupModule($"./js/ad-consent.js?v={FlowOS.Web.AssetVersion.OfScript("ad-consent")}");
        _module.Mode = JSRuntimeMode.Loose;
        _module.Setup<AdConsentNotice.Visitor>("visitor").SetResult(new AdConsentNotice.Visitor(Visitor, "Mozilla/5.0"));
    }

    private IRenderedComponent<AdConsentNotice> Came(string address)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(address);
        return Render<AdConsentNotice>(p => p.Add(c => c.Page, Page));
    }

    [Theory]
    [InlineData("s/breath")]
    [InlineData("s/breath?fbclid=")]
    [InlineData("s/breath?fbclid=%3Cscript%3E")]
    public void AVisitorWhoCameNoOtherWay_IsNotAsked(string address)
    {
        var cut = Came(address);

        Assert.Empty(cut.FindAll("section.adc"));
        Assert.Empty(_consent.Asked);
    }

    [Fact]
    public void AnOwnerWithNoConnection_AsksNobody()
    {
        _consent.Ask = null;

        var cut = Came("s/breath?fbclid=abc");

        Assert.Empty(cut.FindAll("section.adc"));
        Assert.Equal(Page, Assert.Single(_consent.Asked));
    }

    [Fact]
    public void TheNotice_NamesTheRecipient_AndKeepsNothingByItself()
    {
        var cut = Came("s/breath?fbclid=abc");

        cut.WaitForAssertion(() => Assert.Contains("Простір Дихання", cut.Find("section.adc").TextContent, StringComparison.Ordinal));
        Assert.Empty(_consent.Allowed);
        _module.VerifyNotInvoke("visitor");
    }

    [Fact]
    public void Allowing_KeepsTheClickUnderTheBrowsersKey()
    {
        var cut = Came("s/breath?fbclid=abc");

        cut.Find("[data-testid=ad-consent-allow]").Click();

        cut.WaitForAssertion(() => Assert.Equal((Page, Visitor, "abc", "Mozilla/5.0"), Assert.Single(_consent.Allowed)));
        Assert.Empty(cut.FindAll("section.adc"));
    }

    [Fact]
    public void Refusing_KeepsNothing_AndSetsNoKey()
    {
        var cut = Came("s/breath?fbclid=abc");

        cut.Find("[data-testid=ad-consent-deny]").Click();

        cut.WaitForAssertion(() => _module.VerifyInvoke("remember"));
        Assert.Empty(cut.FindAll("section.adc"));
        Assert.Empty(_consent.Allowed);
        _module.VerifyNotInvoke("visitor");
    }

    [Fact]
    public void AnAnswerOfThisVisit_IsNotAskedAgain()
    {
        _module.Setup<bool>("answered", "space:1").SetResult(true);

        var cut = Came("s/breath?fbclid=abc");

        Assert.Empty(cut.FindAll("section.adc"));
    }
}

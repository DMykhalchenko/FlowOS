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

    // Boards SpaceBookAdConsent and DeskAdConsent: a booking page draws both notices, and the width lets exactly one of them ask.
    [Theory]
    [InlineData(AdConsentPlace.InSheet, true, true)]
    [InlineData(AdConsentPlace.InSheet, false, false)]
    [InlineData(AdConsentPlace.BesideSheet, true, false)]
    [InlineData(AdConsentPlace.BesideSheet, false, true)]
    [InlineData(AdConsentPlace.Page, true, true)]
    [InlineData(AdConsentPlace.Page, false, true)]
    public void OnABooking_TheSheetAsksOnAPhone_AndTheFootOfThePageFromATablet(AdConsentPlace place, bool narrow, bool asks)
    {
        _module.Setup<bool>("narrow").SetResult(narrow);
        Services.GetRequiredService<NavigationManager>().NavigateTo("s/breath?fbclid=abc");

        var cut = Render<AdConsentNotice>(p => p.Add(c => c.Page, Page).Add(c => c.Place, place));

        Assert.Equal(asks ? 1 : 0, cut.FindAll("section.adc").Count);
        Assert.Equal(asks ? 1 : 0, _consent.Asked.Count);
        Assert.Equal(asks && place is AdConsentPlace.InSheet, cut.FindAll("section.adc--sheet").Count == 1);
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

        cut.FindAll(".adc-keys button")[1].Click();

        cut.WaitForAssertion(() => Assert.Equal((Page, Visitor, "abc", "Mozilla/5.0"), Assert.Single(_consent.Allowed)));
        Assert.Empty(cut.FindAll("section.adc"));
    }

    [Fact]
    public void Refusing_KeepsNothing_AndSetsNoKey()
    {
        var cut = Came("s/breath?fbclid=abc");

        cut.FindAll(".adc-keys button")[0].Click();

        cut.WaitForAssertion(() => _module.VerifyInvoke("remember"));
        Assert.Empty(cut.FindAll("section.adc"));
        Assert.Empty(_consent.Allowed);
        _module.VerifyNotInvoke("visitor");
    }

    [Fact]
    public void Refusing_WithAKeyOfAnEarlierVisit_TakesThePermissionBack()
    {
        _module.Setup<Guid?>("known").SetResult(Visitor);
        var cut = Came("s/breath?fbclid=abc");

        cut.FindAll(".adc-keys button")[0].Click();

        cut.WaitForAssertion(() => Assert.Equal((Page, Visitor), Assert.Single(_consent.Refused)));
        Assert.Empty(_consent.Allowed);
    }

    [Fact]
    public void AnotherPageUnderTheSameNotice_IsNotAnsweredForByTheFirstQuestion()
    {
        var cut = Came("s/breath?fbclid=abc");
        cut.WaitForAssertion(() => cut.Find("section.adc"));

        cut.Render(p => p.Add(c => c.Page, new AdPage.Space("another")));

        Assert.Empty(cut.FindAll("section.adc"));
        Assert.Empty(_consent.Allowed);
    }

    [Fact]
    public void AnAnswerOfThisVisit_IsNotAskedAgain()
    {
        _module.Setup<bool>("answered", "space:1").SetResult(true);

        var cut = Came("s/breath?fbclid=abc");

        Assert.Empty(cut.FindAll("section.adc"));
    }
}

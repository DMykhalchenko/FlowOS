// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Integrations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #13976 — the quiet link and its window: drawn only for a visitor of an ad, on by default, and off at once.
public sealed class AdPrivacyWindowTests : FlowOSTestContext
{
    private static readonly AdPage Page = new AdPage.Space("dyhannia");
    private static readonly Guid Visitor = Guid.NewGuid();

    private readonly FakeAdPrivacyClient _client = new();
    private readonly BunitJSModuleInterop _module;

    public AdPrivacyWindowTests()
    {
        Services.AddSingleton<IAdPrivacyClient>(_client);
        _module = JSInterop.SetupModule($"./js/ad-privacy.js?v={FlowOS.Web.AssetVersion.OfScript("ad-privacy")}");
        _module.Mode = JSRuntimeMode.Loose;
    }

    private (IRenderedComponent<AdPrivacyLink> Link, IRenderedComponent<AdPrivacyWindow> Window) Open(bool isTeacher = false, AdPage? window = null)
    {
        _client.Owner = new AdPrivacyOwner("space:1", "Простір Дихання", isTeacher, "click");
        var shown = Render<AdPrivacyWindow>(p => p.Add(w => w.Page, window ?? Page));
        var link = Render<AdPrivacyLink>(p => p.Add(l => l.Page, Page).Add(l => l.Place, AdPrivacyPlace.Sentence));
        link.Find(".apl-key").Click();
        return (link, shown);
    }

    [Fact]
    public void WhoeverCameWithoutAnAd_GetsNoMarkup()
    {
        var link = Render<AdPrivacyLink>(p => p.Add(l => l.Page, Page).Add(l => l.Place, AdPrivacyPlace.Hero));

        Assert.Equal(Page, Assert.Single(_client.Asked));
        Assert.Empty(link.Markup.Trim());
        _module.VerifyNotInvoke("follow");
    }

    [Fact]
    public void TheLink_IsHidden_UntilTheBrowserSaysMarketingIsNotRefused()
    {
        var (link, _) = Open();

        Assert.True(link.Find(".apl").HasAttribute("hidden"));
        _module.VerifyInvoke("follow");
        Assert.Equal("button", link.Find(".apl-key").GetAttribute("type"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheWindow_NamesTheOwner_AndTheSwitchIsOn(bool isTeacher)
    {
        var (_, window) = Open(isTeacher);

        window.WaitForAssertion(() => Assert.Contains("Простір Дихання", window.Find(".apw-who").TextContent, StringComparison.Ordinal));
        Assert.Equal("true", window.Find("[role=switch]").GetAttribute("aria-checked"));
        Assert.Equal(Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>>()[isTeacher ? "AdPrivacy.Switch.Teacher" : "AdPrivacy.Switch.Space"].Value,
            window.Find(".apw-name").TextContent);
        Assert.Equal("_blank", window.Find(".apw-more").GetAttribute("target"));
    }

    [Fact]
    public void TheWindowOfAnotherPage_StaysClosed()
    {
        var (_, window) = Open(window: new AdPage.Space("other"));

        Assert.Empty(window.FindAll(".apw-title"));
    }

    [Fact]
    public void SwitchedOff_WhatWaitsIsDeleted()
    {
        _module.Setup<string?>("turnOff", "space:1").SetResult(Visitor.ToString());
        var (_, window) = Open();

        window.WaitForElement("[role=switch]").Click();

        window.WaitForAssertion(() => Assert.Equal(("space:1", Visitor), Assert.Single(_client.TurnedOff)));
        Assert.Equal("false", window.Find("[role=switch]").GetAttribute("aria-checked"));
    }

    [Fact]
    public void SwitchedOff_BeforeAnyForm_ThereIsNothingToDelete()
    {
        var (_, window) = Open();

        window.WaitForElement("[role=switch]").Click();

        window.WaitForAssertion(() => Assert.Equal("false", window.Find("[role=switch]").GetAttribute("aria-checked")));
        _module.VerifyInvoke("turnOff");
        Assert.Empty(_client.TurnedOff);
    }

    [Fact]
    public void AFailure_PutsTheSwitchBack_AndSaysSo()
    {
        _module.Setup<string?>("turnOff", "space:1").SetResult(Visitor.ToString());
        _client.Failure = new InvalidOperationException("down");
        var (_, window) = Open();

        window.WaitForElement("[role=switch]").Click();

        window.WaitForAssertion(() => window.Find("[role=alert]"));
        Assert.Equal("true", window.Find("[role=switch]").GetAttribute("aria-checked"));
        _module.VerifyInvoke("turnOn");
    }

    [Fact]
    public void SwitchedOffEarlier_ItOpensOff_AndCanBeSwitchedOn()
    {
        _module.Setup<bool>("isOff", "space:1").SetResult(true);
        var (_, window) = Open();
        window.WaitForAssertion(() => Assert.Equal("false", window.Find("[role=switch]").GetAttribute("aria-checked")));

        window.Find("[role=switch]").Click();

        window.WaitForAssertion(() => Assert.Equal("true", window.Find("[role=switch]").GetAttribute("aria-checked")));
        _module.VerifyInvoke("turnOn");
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "space:1|click")]
    public void TheFieldOfAPostedForm_IsAlwaysThere(bool fromAnAd, string value)
    {
        if (fromAnAd)
            _client.Owner = new AdPrivacyOwner("space:1", "Простір Дихання", false, "click");

        var cut = Render<AdClickField>(p => p.Add(f => f.Page, Page));

        cut.WaitForAssertion(() => Assert.Equal(value, cut.Find("input[name=AdClick]").GetAttribute("value") ?? string.Empty));
    }
}

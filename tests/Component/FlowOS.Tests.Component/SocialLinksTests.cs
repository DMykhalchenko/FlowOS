// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Settings;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #7051 — the shared «Соцмережі» editor: seven keys, one open at a time, validation before any change is raised.
public sealed class SocialLinksTests : FlowOSTestContext
{
    private readonly List<SocialLinkChange> _raised = [];
    private BunitJSModuleInterop? _module;

    private IRenderedComponent<SocialLinks> RenderEditor(Dictionary<SocialNetwork, string?>? links = null, bool loading = false)
    {
        _module = JSInterop.SetupModule($"./js/social-links.js?v={FlowOS.Web.AssetVersion.Current}");
        _module.SetupVoid("focusByName", _ => true).SetVoidResult();
        _module.Setup<bool>("copyText", _ => true).SetResult(true);

        var stored = links ?? [];
        return Render<SocialLinks>(p => p
            .Add(c => c.Links, stored)
            .Add(c => c.Loading, loading)
            .Add(c => c.NamePrefix, "studio-social")
            .Add(c => c.OnChanged, EventCallback.Factory.Create<SocialLinkChange>(this, change =>
            {
                _raised.Add(change);
                stored[change.Network] = change.Url;
            })));
    }

    // The visibility checklist's «Контакт» sends a teacher here to add a messenger: its field is open and on screen, with no key to find first.
    [Fact]
    public void OpenOnArrival_ShowsThatNetworksField_AndBringsItIntoView()
    {
        _module = JSInterop.SetupModule($"./js/social-links.js?v={FlowOS.Web.AssetVersion.Current}");
        _module.SetupVoid("revealByName", _ => true).SetVoidResult();

        var cut = Render<SocialLinks>(p => p
            .Add(c => c.Links, new Dictionary<SocialNetwork, string?>())
            .Add(c => c.NamePrefix, "studio-social")
            .Add(c => c.OpenOnArrival, SocialNetwork.Telegram));

        Assert.NotNull(cut.Find(FieldFor(SocialNetwork.Telegram)));
        Assert.Equal("studio-social-telegram", _module.VerifyInvoke("revealByName").Arguments[0]);
    }

    private static string FieldFor(SocialNetwork network) => $"input[name='studio-social-{network.ToString().ToLowerInvariant()}']";

    [Fact]
    public void RendersOneKeyPerNetwork_InTheEnumsOrder_AndNoFieldUntilOneIsOpened()
    {
        var cut = RenderEditor();

        Assert.Equal(Enum.GetValues<SocialNetwork>().Length, cut.FindAll(".sl-key").Count);
        Assert.Empty(cut.FindAll("input"));
    }

    [Fact]
    public void ASetNetwork_IsNamedAsSet_AndAnEmptyOneAsNotSet()
    {
        var cut = RenderEditor(new() { [SocialNetwork.Telegram] = "https://t.me/maria" });

        var keys = cut.FindAll(".sl-key");
        Assert.Contains("sl-key--set", keys[(int)SocialNetwork.Telegram].ClassName);
        Assert.EndsWith("— set", keys[(int)SocialNetwork.Telegram].GetAttribute("aria-label"));
        Assert.EndsWith("— not set", keys[(int)SocialNetwork.Instagram].GetAttribute("aria-label"));
    }

    [Fact]
    public void OpeningAKey_ShowsItsField_AndOpeningAnotherReplacesIt()
    {
        var cut = RenderEditor();

        cut.FindAll(".sl-key")[(int)SocialNetwork.Instagram].Click();
        Assert.Single(cut.FindAll(FieldFor(SocialNetwork.Instagram)));

        cut.FindAll(".sl-key")[(int)SocialNetwork.YouTube].Click();
        Assert.Empty(cut.FindAll(FieldFor(SocialNetwork.Instagram)));
        Assert.Single(cut.FindAll(FieldFor(SocialNetwork.YouTube)));
    }

    [Fact]
    public void AValidHandle_RaisesTheCanonicalUrl_AndShowsItInTheField()
    {
        var cut = RenderEditor();
        cut.FindAll(".sl-key")[(int)SocialNetwork.Instagram].Click();

        cut.Find(FieldFor(SocialNetwork.Instagram)).Change("@maria");

        Assert.Equal([new SocialLinkChange(SocialNetwork.Instagram, "https://instagram.com/maria")], _raised);
        Assert.Equal("https://instagram.com/maria", cut.Find(FieldFor(SocialNetwork.Instagram)).GetAttribute("value"));
    }

    [Fact]
    public void AnotherNetworksUrl_IsRefusedBeforeAnyChangeIsRaised()
    {
        var cut = RenderEditor();
        cut.FindAll(".sl-key")[(int)SocialNetwork.Instagram].Click();

        cut.Find(FieldFor(SocialNetwork.Instagram)).Change("https://t.me/maria");

        Assert.Empty(_raised);
        Assert.Single(cut.FindAll(".sl-err"));
        Assert.Contains("Instagram", cut.Find(".sl-err").TextContent);
    }

    [Fact]
    public void AnInvalidEdit_KeepsTheStoredValueAndDoesNotBlockAnotherNetwork()
    {
        var cut = RenderEditor(new() { [SocialNetwork.Telegram] = "https://t.me/maria" });
        cut.FindAll(".sl-key")[(int)SocialNetwork.Instagram].Click();
        cut.Find(FieldFor(SocialNetwork.Instagram)).Change("nonsense!");

        cut.FindAll(".sl-key")[(int)SocialNetwork.Telegram].Click();
        cut.Find(FieldFor(SocialNetwork.Telegram)).Change("@olena");

        Assert.Equal([new SocialLinkChange(SocialNetwork.Telegram, "https://t.me/olena")], _raised);
    }

    [Fact]
    public void BlankingASetField_RaisesAClear()
    {
        var cut = RenderEditor(new() { [SocialNetwork.Website] = "https://maria.example" });
        cut.FindAll(".sl-key")[(int)SocialNetwork.Website].Click();

        cut.Find(FieldFor(SocialNetwork.Website)).Change("  ");

        Assert.Equal([new SocialLinkChange(SocialNetwork.Website, null)], _raised);
    }

    [Fact]
    public void BlankingAnEmptyField_RaisesNothing()
    {
        var cut = RenderEditor();
        cut.FindAll(".sl-key")[(int)SocialNetwork.Website].Click();

        cut.Find(FieldFor(SocialNetwork.Website)).Change(string.Empty);

        Assert.Empty(_raised);
    }

    [Fact]
    public void TheClearKey_RaisesAClear_ForTheOpenNetwork()
    {
        var cut = RenderEditor(new() { [SocialNetwork.TikTok] = "https://tiktok.com/@maria" });
        cut.FindAll(".sl-key")[(int)SocialNetwork.TikTok].Click();

        cut.FindAll(".sl-act")[1].Click();

        Assert.Equal([new SocialLinkChange(SocialNetwork.TikTok, null)], _raised);
    }

    [Fact]
    public void CopyAndClear_AppearOnlyForASetNetwork()
    {
        var cut = RenderEditor(new() { [SocialNetwork.Viber] = "https://invite.viber.com/?g2=abc" });

        cut.FindAll(".sl-key")[(int)SocialNetwork.Instagram].Click();
        Assert.Empty(cut.FindAll(".sl-act"));

        cut.FindAll(".sl-key")[(int)SocialNetwork.Viber].Click();
        Assert.Equal(2, cut.FindAll(".sl-act").Count);
    }

    [Fact]
    public void Copy_WritesTheStoredUrl_AndConfirmsInALiveRegion()
    {
        var cut = RenderEditor(new() { [SocialNetwork.Facebook] = "https://facebook.com/maria" });
        cut.FindAll(".sl-key")[(int)SocialNetwork.Facebook].Click();

        cut.FindAll(".sl-act")[0].Click();

        cut.WaitForAssertion(() => Assert.Equal("Copied", cut.Find(".sl-live").TextContent));
        var call = Assert.Single(_module!.Invocations, i => i.Identifier == "copyText");
        Assert.Equal("https://facebook.com/maria", call.Arguments[0]);
    }

    [Fact]
    public void Loading_ShowsSkeletonKeysAndNoRealKey()
    {
        var cut = RenderEditor(loading: true);

        Assert.Equal(Enum.GetValues<SocialNetwork>().Length, cut.FindAll(".sl-skel").Count);
        Assert.Empty(cut.FindAll(".sl-key"));
    }
}

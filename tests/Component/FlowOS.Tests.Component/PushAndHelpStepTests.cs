// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Help;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-D1 (#10828, boards DeskPushHowTo / DeskHelpStep): the push instruction and the contextual help are the PANEL's content from 1024 px — «‹ <where it came from>» on top, the content, and the foot's round
// key(s): «Готово» alone for the instruction, «Назад» alone for the help. Below 1024 px they are the sheets they were, so every part that is new is asserted next to the part that must not have changed.
public sealed class PushAndHelpStepTests : FlowOSTestContext
{
    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;
    private readonly HelpSheetState _help = new();
    private int _closed;

    public PushAndHelpStepTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IHelpCatalogue>(new EmbeddedHelpCatalogue(typeof(EmbeddedHelpCatalogue).Assembly));
        Services.AddSingleton<IHelpShotCatalogue>(new NoShots());
        Services.AddSingleton(_help);
    }

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    private IRenderedComponent<PanelStepChrome> RenderChrome(Action<ComponentParameterCollectionBuilder<PanelStepChrome>> set) =>
        Render<PanelStepChrome>(p =>
        {
            p.Add(x => x.OnBack, EventCallback.Factory.Create(this, () => _closed++));
            set(p);
        });

    [Fact]
    public void TheShell_WithNoBackKey_HasTheMainKeyAlone_AndWithNoAction_HasBackAlone()
    {
        var mainOnly = RenderChrome(p => p.Add(x => x.ActionLabel, "Done").Add(x => x.ShowBack, false).Add(x => x.RegisterDock, false)
            .Add(x => x.OnAction, EventCallback.Factory.Create(this, () => _closed += 10)));
        Assert.Equal(["Done"], mainOnly.FindAll(".psc-foot button.ar-key").Select(b => b.GetAttribute("aria-label")));
        mainOnly.Find(".psc-foot button.ar-key").Click();
        Assert.Equal(10, _closed);

        var backOnly = RenderChrome(p => p.Add(x => x.RegisterDock, false));
        Assert.Equal(["Back"], backOnly.FindAll(".psc-foot button.ar-key").Select(b => b.GetAttribute("aria-label")));
        backOnly.Find(".psc-foot button.ar-key").Click();
        Assert.Equal(11, _closed);
    }

    [Fact]
    public void TheShell_WithoutADockRegistration_LeavesTheDockAlone_AndWithoutATitle_DrawsNone()
    {
        var quiet = RenderChrome(p => p.Add(x => x.RegisterDock, false).Add(x => x.UpLinkOnDeskOnly, true).Add(x => x.ParentTitle, "Правила оренди"));
        Assert.False(Services.GetRequiredService<ShellDockState>().ContextActive);
        Assert.Empty(quiet.FindAll(".psc-title"));
        Assert.Contains("psc--up-desk", quiet.Find(".psc").ClassList);
        Assert.Equal("Правила оренди", quiet.Find("button.psc-up").TextContent.Trim());

        // The control: the same shell with the default registers its keys with the dock.
        RenderChrome(p => p.Add(x => x.Title, "T").Add(x => x.ActionLabel, "Go"));
        Assert.True(Services.GetRequiredService<ShellDockState>().ContextActive);
    }

    [Fact]
    public void ThePushInstruction_IsThePanelsContent_WithTheHostsTitleOnTop_AndOneMainKeyInThePlate()
    {
        var cut = Render<PushHowToSheet>(p => p
            .Add(x => x.ParentTitle, "Needs action")
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => _closed++)));

        Assert.DoesNotContain("fsh-sheet--centered", cut.Find(".fsh-sheet").ClassList);
        Assert.Equal("Needs action", cut.Find("button.psc-up").TextContent.Trim());
        Assert.Equal("ph-title", cut.Find(".psc-title").Id);
        Assert.Equal("ph-title", cut.Find(".fsh-sheet").GetAttribute("aria-labelledby"));
        Assert.Equal(["Done"], cut.FindAll(".psc-foot button.ar-key").Select(b => b.GetAttribute("aria-label")));
        Assert.False(Services.GetRequiredService<ShellDockState>().ContextActive);

        // What the phone keeps: the sheet's own main key is still in the markup (CSS hides it from 1024 px).
        Assert.Single(cut.FindAll("button.ph-done"));

        cut.Find(".psc-foot button.ar-key").Click();
        cut.Find("button.psc-up").Click();
        Assert.Equal(2, _closed);
    }

    [Fact]
    public void TheHelp_OverNoPanel_IsThePanelOverThePage_WithNoLinkOnTop_AndBackAlone()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("uk");
        var cut = Render<HelpSheet>();
        _help.Open("create-series");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".hsh")));
        Assert.DoesNotContain("fsh-sheet--centered", cut.Find(".fsh-sheet").ClassList);
        Assert.Empty(cut.FindAll("button.psc-up"));
        Assert.Equal(["Назад"], cut.FindAll(".psc-foot button.ar-key").Select(b => b.GetAttribute("aria-label")));
        Assert.NotEmpty(cut.FindAll("a.hsh-full"));
        Assert.False(Services.GetRequiredService<ShellDockState>().ContextActive);

        cut.Find(".psc-foot button.ar-key").Click();
        Assert.Null(_help.OpenSlug);
    }

    [Fact]
    public void TheHelp_OverAPanel_SaysWhichPanelItTookThePlaceOf_AndAnOverlayOrAWindowIsNotOne()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("uk");
        var sheets = Services.GetRequiredService<SheetHostState>();
        sheets.Upsert(new SheetEntry(Guid.NewGuid(), _ => { }, "Правила оренди", null, "hrs", () => Task.CompletedTask, null));
        var cut = Render<HelpSheet>();

        _help.Open("create-series");

        cut.WaitForAssertion(() => Assert.Equal("Правила оренди", cut.Find("button.psc-up").TextContent.Trim()));
        Assert.Contains("psc--up-desk", cut.Find(".psc").ClassList);

        // The negative half: with only a centred window and a full-screen overlay under it there is no panel to name.
        _help.Close();
        sheets.Upsert(new SheetEntry(Guid.NewGuid(), _ => { }, "Скасувати запис?", null, "fsh-sheet--centered", () => Task.CompletedTask, null));
        sheets.Upsert(new SheetEntry(Guid.NewGuid(), _ => { }, "Презентація", null, "fsh-sheet--full", () => Task.CompletedTask, null));
        sheets.Remove(sheets.Entries.First(e => e.Label == "Правила оренди").Id);
        _help.Open("create-series");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".hsh")));
        Assert.Empty(cut.FindAll("button.psc-up"));
    }

    private sealed class NoShots : IHelpShotCatalogue
    {
        public string? Window => null;

        public IReadOnlyList<HelpShot> For(string slug, int step) => [];
    }
}

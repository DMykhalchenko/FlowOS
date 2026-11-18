// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-D1 (#10828, board DeskAddressStep): «Обрати на мапі» is a STEP of the panel the field stands in from 1024 px — «‹ <the panel>» on top, the map, the round keys «Назад · Обрати» at the panel's foot — and
// the sheet it always was below it. The shell (PanelStepChrome), the body (AddressMapStep) and the picker's choice between the two are asserted here; the host that swaps its own content is asserted beside its page.
public sealed class AddressMapStepTests : FlowOSTestContext
{
    private int _stepOpened;
    private int _back;
    private int _acted;

    public AddressMapStepTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private void TheWindowIsWide(bool wide) =>
        JSInterop.SetupModule($"./js/viewport.js?v={FlowOS.Web.AssetVersion.Current}").Setup<bool>("isAtLeast", 1024).SetResult(wide);

    private IRenderedComponent<AddressMapPicker> RenderPicker(bool hostTakesTheStep)
    {
        return Render<AddressMapPicker>(p =>
        {
            p.Add(x => x.IconOnly, true)
                .Add(x => x.ParentTitle, "Де")
                .Add(x => x.Address, "Маріїнський парк, біля фонтану");
            if (hostTakesTheStep)
                p.Add(x => x.OnOpenStep, EventCallback.Factory.Create(this, () => _stepOpened++));
        });
    }

    [Fact]
    public void TheStepShell_DrawsTheUpLinkTheTitleAndTheFootsRoundKeys()
    {
        var cut = Render<PanelStepChrome>(p => p
            .Add(x => x.ParentTitle, "Де")
            .Add(x => x.Title, "Місце на мапі")
            .Add(x => x.ActionLabel, "Обрати")
            .Add(x => x.OnBack, EventCallback.Factory.Create(this, () => _back++))
            .Add(x => x.OnAction, EventCallback.Factory.Create(this, () => _acted++))
            .AddChildContent("<p class=\"inside\">content</p>"));

        Assert.Equal("Де", cut.Find("button.psc-up").TextContent.Trim());
        Assert.Equal("Місце на мапі", cut.Find(".psc-title").TextContent.Trim());
        Assert.NotEmpty(cut.FindAll(".inside"));

        var foot = cut.FindAll(".psc-foot button.ar-key");
        Assert.Equal(["Back", "Обрати"], foot.Select(b => b.GetAttribute("aria-label")));
        Assert.All(foot, b => Assert.NotNull(b.QuerySelector(".ar-circle")));

        cut.Find(".psc-foot button.ar-key[aria-label='Back']").Click();
        cut.Find(".psc-foot button.ar-key[aria-label='Обрати']").Click();
        cut.Find("button.psc-up").Click();
        Assert.Equal(2, _back);
        Assert.Equal(1, _acted);
    }

    [Fact]
    public async Task TheStepShell_GivesTheSameKeysToTheShellDock_AndTheDockStepsAsideOnADesk()
    {
        var cut = Render<PanelStepChrome>(p => p
            .Add(x => x.Title, "Місце на мапі")
            .Add(x => x.ActionLabel, "Обрати")
            .Add(x => x.ActionEnabled, false)
            .Add(x => x.OnBack, EventCallback.Factory.Create(this, () => _back++))
            .Add(x => x.OnAction, EventCallback.Factory.Create(this, () => _acted++)));

        var dock = Services.GetRequiredService<ShellDockState>().Current!;
        Assert.True(dock.HiddenOnDesktop);
        Assert.Equal(["Back", "Обрати"], dock.Keys!.Select(k => k.Label));
        Assert.False(dock.Keys![1].Enabled);
        Assert.Equal(DockKeyKind.Primary, dock.Keys![1].Kind);

        // No parent, no link: a step that has nothing to say it came from draws no «‹».
        Assert.Empty(cut.FindAll("button.psc-up"));

        await DisposeComponentsAsync();
        Assert.False(Services.GetRequiredService<ShellDockState>().ContextActive);
    }

    [Fact]
    public void AtADesk_APanelHost_TakesTheStep_AndThePickerOpensNoSheet()
    {
        TheWindowIsWide(true);
        var cut = RenderPicker(hostTakesTheStep: true);

        cut.Find("button.amp-trigger").Click();

        cut.WaitForAssertion(() => Assert.Equal(1, _stepOpened));
        Assert.Empty(cut.FindAll(".fsh-sheet"));
        Assert.Empty(cut.FindAll(".psc"));
    }

    // The negative halves: below the panel's line the host's step is NOT taken — the sheet over the page stays — and a picker whose host says nothing never took one.
    [Fact]
    public void BelowTheDesk_ThePickerOpensItsOwnSheetWithTheStep_AndTheHostIsNotAsked()
    {
        TheWindowIsWide(false);
        var cut = RenderPicker(hostTakesTheStep: true);

        cut.Find("button.amp-trigger").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fsh-sheet .psc")));
        Assert.Equal(0, _stepOpened);
        Assert.Contains("Маріїнський парк, біля фонтану", cut.Find(".ams-addr").TextContent);
        Assert.NotEmpty(cut.FindAll(".ams-map"));
        Assert.Empty(cut.FindAll(".amp-confirm"));
        Assert.Equal("Де", cut.Find("button.psc-up").TextContent.Trim());
    }

    [Fact]
    public void WithoutAPanelHost_EvenOnADesk_ThePickerOpensItsOwnSheet_AndBackClosesIt()
    {
        TheWindowIsWide(true);
        var cut = RenderPicker(hostTakesTheStep: false);

        cut.Find("button.amp-trigger").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fsh-sheet .psc")));
        Assert.Equal(0, _stepOpened);

        // The sheet is the panel from 1024 px (no Centered), and its back key closes it with nothing picked.
        Assert.DoesNotContain("fsh-sheet--centered", cut.Find(".fsh-sheet").ClassList);
        cut.Find(".psc-foot button.ar-key[aria-label='Back']").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fsh-sheet")));
    }

    [Fact]
    public void ChoosingBeforeTheMapIsUp_PicksNothingAndDoesNotFail()
    {
        TheWindowIsWide(false);
        GeoCoordinates? picked = null;
        var cut = Render<AddressMapPicker>(p => p
            .Add(x => x.IconOnly, true)
            .Add(x => x.ValueChanged, EventCallback.Factory.Create<GeoCoordinates>(this, g => picked = g)));

        cut.Find("button.amp-trigger").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".psc-foot")));
        cut.Find(".psc-foot button.ar-key[aria-label='Choose']").Click();

        // The loose map answered nothing: no point is invented, and the sheet closes like a choose with a map that never started.
        Assert.Null(picked);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fsh-sheet")));
    }
}

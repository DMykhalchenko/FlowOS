using FlowOS.Web.Components.Shared;
using FlowOS.Web.Components.Shared.Settings;
using Xunit;

namespace FlowOS.Tests.Component;

// #2609 — Вигляд returns to the settings ring (reverses #2132's "moves out of settings entirely,
// into the header" for this one category). Instant-apply line-rows, no Save — the twin of every
// other settings body, except the row's action slot holds the live control itself.
public sealed class AppearanceSettingsBodyTests : FlowOSTestContext
{
    public AppearanceSettingsBodyTests()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
    }

    [Fact]
    public void RendersThemeLanguageAndCalendarTextRows()
    {
        var cut = Render<AppearanceSettingsBody>();

        var rows = cut.FindAll(".apr-row");
        Assert.Equal(3, rows.Count);
        cut.FindComponent<FlowThemeSwitch>();
        cut.FindComponent<FlowLanguageSwitcher>();
        cut.Find("button.flow-switch[role=switch]");
    }

    // DEC-289 item 5 (D31-L1, #7521) — «Текст у календарі» is named by the caption of its row.
    [Fact]
    public void CalendarTextSwitch_IsNamedByTheCaptionOfItsRow()
    {
        var cut = Render<AppearanceSettingsBody>();

        var row = cut.FindAll(".apr-row").Last();
        var caption = row.QuerySelector(".k")!.TextContent.Trim();
        Assert.False(string.IsNullOrWhiteSpace(caption));
        Assert.Equal(caption, row.QuerySelector("[role=switch]")!.GetAttribute("aria-label"));
    }

    // The segmented form (boards Profile / NavProfile): the two groups are named by their label, and every choice is a radio named by its own text.
    [Fact]
    public void SegmentedChoices_AreRadiosNamedByTheirText_InGroupsNamedByTheirLabel()
    {
        JSInterop.Setup<string>("flowosTheme.getMode").SetResult("light");
        var cut = Render<AppearanceSettingsBody>(p => p.Add(c => c.Segmented, true));

        var groups = cut.FindAll("[role=radiogroup]");
        Assert.Equal(2, groups.Count);
        Assert.All(groups, g => Assert.False(string.IsNullOrWhiteSpace(g.GetAttribute("aria-label"))));
        // axe aria-allowed-role: a <form> cannot be a radiogroup, so the group sits inside the form that posts the language.
        Assert.Empty(cut.FindAll("form[role]"));
        Assert.Single(cut.FindAll("form [role=radiogroup]"));
        var radios = cut.FindAll("[role=radio]");
        Assert.NotEmpty(radios);
        Assert.All(radios, r => Assert.False(string.IsNullOrWhiteSpace(r.GetAttribute("aria-label") ?? r.TextContent)));
    }

    // #7228 — «Текст у календарі»: off by default, applied the moment it is pressed, stored on the device.
    [Fact]
    public void CalendarTextSwitch_IsOffByDefault()
    {
        var cut = Render<AppearanceSettingsBody>();

        Assert.Equal("false", cut.Find("button.flow-switch").GetAttribute("aria-checked"));
    }

    [Fact]
    public void CalendarTextSwitch_Press_TurnsItOnAndSavesToTheDevice()
    {
        var prefs = JSInterop.SetupModule($"./js/calendar-prefs.js?v={FlowOS.Web.AssetVersion.Current}");
        prefs.Setup<bool>("getText").SetResult(false);
        prefs.SetupVoid("setText", _ => true).SetVoidResult();
        var cut = Render<AppearanceSettingsBody>();

        cut.Find("button.flow-switch").Click();

        Assert.Equal("true", cut.Find("button.flow-switch").GetAttribute("aria-checked"));
        var saved = Assert.Single(prefs.Invocations, i => i.Identifier == "setText");
        Assert.Equal(true, saved.Arguments[0]);
    }

    [Fact]
    public void CalendarTextSwitch_ReadsTheStoredChoice()
    {
        var prefs = JSInterop.SetupModule($"./js/calendar-prefs.js?v={FlowOS.Web.AssetVersion.Current}");
        prefs.Setup<bool>("getText").SetResult(true);

        var cut = Render<AppearanceSettingsBody>();

        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("button.flow-switch").GetAttribute("aria-checked")));
    }
}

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
    public void RendersTheThemeAndLanguageRowsOnly()
    {
        var cut = Render<AppearanceSettingsBody>();

        // The boards draw two rows; the third of #7228 («Текст у календарі») was deleted (#10828, owner 2026-11-19), and with it the switch.
        var rows = cut.FindAll(".apr-row");
        Assert.Equal(2, rows.Count);
        cut.FindComponent<FlowThemeSwitch>();
        cut.FindComponent<FlowLanguageSwitcher>();
        Assert.Empty(cut.FindAll("[role=switch]"));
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

}

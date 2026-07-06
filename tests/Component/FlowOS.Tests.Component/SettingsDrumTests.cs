using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// SettingsDrum — the unified settings shell (#1890): role-filtered category drum + the active body.
public sealed class SettingsDrumTests : FlowOSTestContext
{
    private static readonly IReadOnlyList<SettingsCategory> Categories =
    [
        new("appearance", "Вигляд"),
        new("security", "Безпека"),
        new("disciplines", "Дисципліни", Locked: true),
    ];

    [Fact]
    public void RendersCategoryDrum_AndActiveBody()
    {
        var cut = Render<SettingsDrum>(ps => ps
            .Add(p => p.Categories, Categories)
            .Add(p => p.ActiveId, "appearance")
            .Add(p => p.ChildContent, (RenderFragment)(b => b.AddMarkupContent(0, "<p class=\"body-probe\">Тема</p>"))));

        Assert.Contains("sd-body", cut.Markup);
        Assert.Contains("body-probe", cut.Markup);   // the page-supplied body renders in the slot
        Assert.Contains("Вигляд", cut.Markup);        // active category label is the title
    }

    [Fact]
    public void LockedCategory_IsInert()
    {
        var cut = Render<SettingsDrum>(ps => ps
            .Add(p => p.Categories, Categories)
            .Add(p => p.ActiveId, "security")
            .Add(p => p.ChildContent, (RenderFragment)(b => b.AddMarkupContent(0, "<span>body</span>"))));

        // A locked category renders as an inert element (aria-disabled), never a clickable button.
        Assert.Contains("aria-disabled", cut.Markup);
    }

    // #1991 regression: SettingsCategoryDrum forwarded ActiveId to FlowRing as `ActiveId="ActiveId"`
    // (no @), which Razor compiles as the literal string "ActiveId" rather than the parameter's value.
    // FlowRing's IndexOf never matched, so it silently fell back to index 0 — the ring always centred
    // the *first* category regardless of ActiveId. Categories is ordered so the expected active item
    // ("security") is NOT first, so this fails if the binding regresses to a literal/fallback again.
    [Fact]
    public void ActiveCategory_IsTheOneCentredInTheRing_NotJustTheFirst()
    {
        var cut = Render<SettingsDrum>(ps => ps
            .Add(p => p.Categories, Categories)
            .Add(p => p.ActiveId, "security")
            .Add(p => p.ChildContent, (RenderFragment)(b => b.AddMarkupContent(0, "<span>body</span>"))));

        Assert.Equal("Безпека", cut.Find(".fr-d0 .fr-cell-label").TextContent);
    }
}

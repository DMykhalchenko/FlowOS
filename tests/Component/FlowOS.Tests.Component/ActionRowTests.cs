// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K1 (#9494, owner 04.11) — every key of the row draws a visible label under its circle, the main key too. The 03.11 «main key without a label» is withdrawn;
// a key whose aria-label is longer than a key can hold draws DockKey.VisibleLabel (one verb) and keeps the full Label as its accessible name.
public sealed class ActionRowTests : FlowOSTestContext
{
    private static DockKey Key(string label, DockKeyKind kind, string? visible = null) =>
        new(label, "check", EventCallback.Empty, kind, VisibleLabel: visible);

    [Theory]
    [InlineData(DockKeyKind.Default)]
    [InlineData(DockKeyKind.Primary)]
    [InlineData(DockKeyKind.Danger)]
    [InlineData(DockKeyKind.Destructive)]
    public void EveryKeyKind_DrawsANonEmptyVisibleLabel(DockKeyKind kind)
    {
        var cut = Render<ActionRow>(p => p.Add(r => r.Keys, [Key("Готово", kind)]));

        var label = Assert.Single(cut.FindAll(".ar-key .ar-label"));
        Assert.Equal("Готово", label.TextContent.Trim());
    }

    [Fact]
    public void AKeyWithAVisibleLabel_DrawsIt_AndKeepsTheFullLabelAsItsAccessibleName()
    {
        var cut = Render<ActionRow>(p => p.Add(r => r.Keys, [Key("Запропонувати співпрацю", DockKeyKind.Primary, visible: "Запропонувати")]));

        Assert.Equal("Запропонувати", cut.Find(".ar-key .ar-label").TextContent.Trim());
        Assert.Equal("Запропонувати співпрацю", cut.Find(".ar-key").GetAttribute("aria-label"));
    }

    [Fact]
    public void TheMainKeyIsStillTheGreenOne_AndNoKeyIsDrawnWithoutItsLabelSpan()
    {
        var cut = Render<ActionRow>(p => p.Add(r => r.Keys, [Key("Змінити", DockKeyKind.Default), Key("Прийняти", DockKeyKind.Primary)]));

        var keys = cut.FindAll(".ar-key");
        Assert.Equal(2, keys.Count);
        Assert.All(keys, k => Assert.Single(k.QuerySelectorAll(".ar-label")));
        Assert.Contains("ar-key--main", keys[1].ClassName);
    }
    // #12415 (board RefundUnconfirmedTerminalNoAmount) — a lone key that keeps its cell is on the two-key grid; any other lone key stays in the middle (D52-K20).
    [Theory]
    [InlineData(false, "ar--one", "ar--two")]
    [InlineData(true, "ar--two", "ar--one")]
    public void ALoneKey_StandsInTheMiddle_UnlessItKeepsTheFirstCell(bool keeps, string grid, string other)
    {
        var cut = Render<ActionRow>(p => p.Add(r => r.Keys, [new DockKey("Не пройшло", "close", EventCallback.Empty, KeepsFirstCell: keeps)]));

        var row = cut.Find(".ar").ClassName!;
        Assert.Contains(grid, row);
        Assert.DoesNotContain(other, row);
    }

    // D52-X13 (#10560, board AlarmManualOn) — only a key that opts in draws its label in the take green; the other main keys keep the grey one.
    [Fact]
    public void OnlyAMainKeyThatAsksForIt_DrawsItsLabelInTheTakeGreen()
    {
        var plain = Render<ActionRow>(p => p.Add(r => r.Keys, [Key("Прийняти", DockKeyKind.Primary)]));
        var green = Render<ActionRow>(p => p.Add(r => r.Keys, [new DockKey("Відбій", "check", EventCallback.Empty, DockKeyKind.Primary, TakeLabel: true)]));

        Assert.DoesNotContain("ar-key--take-label", plain.Find(".ar-key").ClassName);
        Assert.Contains("ar-key--take-label", green.Find(".ar-key").ClassName);
        Assert.Contains("ar-key--main", green.Find(".ar-key").ClassName);
    }

    // D52-K19 (board DockKeyGrid, #10413) — the keys stand on a grid of three cells; the row says which grid it is.
    private static DockKey RoleKey(string label, string? role) =>
        new(label, "check", EventCallback.Empty, DockKeyKind.Default, Role: role);

    [Fact]
    public void ThreeKeys_FillTheThreeCells_NoGridClass()
    {
        var cut = Render<ActionRow>(p => p.Add(r => r.Keys, [Key("Розсилка", DockKeyKind.Default), Key("Змінити", DockKeyKind.Default), Key("Скасувати", DockKeyKind.Danger)]));

        var row = cut.Find(".ar");
        Assert.DoesNotContain("ar--one", row.ClassName);
        Assert.DoesNotContain("ar--two", row.ClassName);
    }

    // D52-K20: no keys, no row — never an empty toolbar holding three cells.
    [Fact]
    public void NoKeys_DrawNoRow_AndAPageBackKeyAloneDrawsNone()
    {
        var empty = Render<ActionRow>(p => p.Add(r => r.Keys, []));
        var onlyPageBack = Render<ActionRow>(p => p.Add(r => r.Keys, [RoleKey("Назад", DockRoles.PageBack)]));

        Assert.Empty(empty.FindAll(".ar"));
        Assert.Empty(onlyPageBack.FindAll(".ar"));
    }

    [Fact]
    public void TwoKeys_StandInCellsOneAndThree()
    {
        var cut = Render<ActionRow>(p => p.Add(r => r.Keys, [RoleKey("Назад", DockRoles.Back), Key("Скасувати заняття", DockKeyKind.Danger)]));

        Assert.Contains("ar--two", cut.Find(".ar").ClassName);
        Assert.Equal(2, cut.FindAll(".ar-key").Count);
    }

    [Fact]
    public void ALoneKey_StandsInTheMiddleCell_WhetherItIsBackOrTheMainKey()
    {
        var back = Render<ActionRow>(p => p.Add(r => r.Keys, [RoleKey("Назад", DockRoles.Back)]));
        var main = Render<ActionRow>(p => p.Add(r => r.Keys, [Key("Відновити", DockKeyKind.Primary)]));

        Assert.Contains("ar--one", back.Find(".ar").ClassName);
        Assert.Contains("ar--one", main.Find(".ar").ClassName);
        Assert.DoesNotContain("ar--back", back.Find(".ar").ClassName);
    }

    [Fact]
    public void TheFootDropsTheDrillInExit_SoALoneBackBesideItIsStillTwoKeysNotThree()
    {
        var cut = Render<ActionRow>(p => p
            .Add(r => r.Variant, "foot")
            .Add(r => r.Keys, [RoleKey("Назад", DockRoles.Exit), Key("Змінити", DockKeyKind.Default), Key("Скасувати", DockKeyKind.Danger)]));

        Assert.Contains("ar--two", cut.Find(".ar").ClassName);
    }
}

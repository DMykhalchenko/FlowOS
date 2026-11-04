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
}

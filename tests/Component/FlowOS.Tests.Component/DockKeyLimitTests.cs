// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// Owner, 2026-10-21: the dock holds at most three keys. A surface with more actions puts the surplus behind ONE key, «Ще» (DockKeyLimit.Cap), which opens a sheet listing them — nothing is cut, nothing scrolls.
public sealed class DockKeyLimitTests : FlowOSTestContext
{
    private static DockKey Key(string label, DockKeyKind kind = DockKeyKind.Default, Action? onClick = null, bool enabled = true) =>
        new(label, "check", onClick is null ? EventCallback.Empty : EventCallback.Factory.Create(new object(), onClick), kind, enabled);

    [Fact]
    public void ThreeKeysOrFewer_AreLeftAlone()
    {
        var keys = new[] { Key("Back"), Key("A"), Key("B") };

        Assert.Same(keys, DockKeyLimit.Cap(keys, "More", _ => { }));
    }

    [Fact]
    public void MoreThanThree_KeepsTheExit_TheFirstKey_AndOneMore_HoldingTheRest()
    {
        var capped = DockKeyLimit.Cap([Key("Back"), Key("Edit"), Key("Add"), Key("Write"), Key("Copy")], "More", _ => { });

        Assert.Equal(["Back", "Edit", "More"], capped.Select(k => k.Label));
        Assert.Equal(["Add", "Write", "Copy"], capped[2].Overflow!.Select(k => k.Label));          // in the surface's own order, none lost
    }

    [Fact]
    public void ThePrimaryKey_IsTheOneThatStaysOnTheDock()
    {
        var capped = DockKeyLimit.Cap([Key("Back"), Key("Edit"), Key("Message"), Key("Pay", DockKeyKind.Primary), Key("Cancel", DockKeyKind.Danger)], "More", _ => { });

        Assert.Equal(["Back", "Pay", "More"], capped.Select(k => k.Label));
        Assert.Equal(["Edit", "Message", "Cancel"], capped[2].Overflow!.Select(k => k.Label));
    }

    [Fact]
    public async Task PressingMore_HandsTheSurplusToTheSurface()
    {
        IReadOnlyList<DockKey>? opened = null;
        var capped = DockKeyLimit.Cap([Key("Back"), Key("A"), Key("B"), Key("C")], "More", more => opened = more);

        await capped[2].OnClick.InvokeAsync();

        Assert.Equal(["B", "C"], opened!.Select(k => k.Label));
    }

    [Fact]
    public async Task TheMoreSheet_ListsEveryKey_RunsThePressedOne_AndLeavesADisabledOneAlone()
    {
        var ran = new List<string>();
        var closed = 0;
        var keys = new[] { Key("Add", onClick: () => ran.Add("Add")), Key("Copy", onClick: () => ran.Add("Copy"), enabled: false), Key("Cancel", DockKeyKind.Danger, () => ran.Add("Cancel")) };
        var cut = Render<DockMoreSheet>(p => p
            .Add(x => x.Keys, keys)
            .Add(x => x.OnClose, EventCallback.Factory.Create(this, () => closed++)));

        var buttons = cut.FindAll(".dms-key");
        Assert.Equal(["Add", "Copy", "Cancel"], buttons.Select(b => b.TextContent.Trim()));
        Assert.True(buttons[1].HasAttribute("disabled"));
        Assert.Contains("dms-key--danger", buttons[2].ClassName);

        await cut.InvokeAsync(() => buttons[2].Click());

        Assert.Equal(["Cancel"], ran);
        Assert.Equal(1, closed);
        Assert.Equal(["Back"], Services.GetRequiredService<ShellDockState>().Current!.Keys!.Select(k => k.Label));
    }
}

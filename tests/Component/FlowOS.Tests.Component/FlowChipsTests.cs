using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// §4a shared primitive: multi-select chips — selected .chip.on; toggling raises the new selection set.
public sealed class FlowChipsTests : FlowOSTestContext
{
    [Fact]
    public void SelectedChip_CarriesOnClass()
    {
        var cut = Render<FlowChips>(p => p
            .Add(c => c.Options, ["Hatha", "Vinyasa", "Yin"])
            .Add(c => c.Selected, ["Hatha"]));

        var chips = cut.FindAll(".chip");
        Assert.Contains("on", chips[0].ClassList);
        Assert.DoesNotContain("on", chips[1].ClassList);
    }

    [Fact]
    public void TogglingAChip_RaisesSelectedChanged_WithUpdatedSet()
    {
        IReadOnlyList<string> result = [];
        var cut = Render<FlowChips>(p => p
            .Add(c => c.Options, ["Hatha", "Vinyasa", "Yin"])
            .Add(c => c.Selected, ["Hatha"])
            .Add(c => c.SelectedChanged,
                EventCallback.Factory.Create<IReadOnlyList<string>>(this, s => result = s)));

        cut.FindAll(".chip")[1].Click();   // add Vinyasa

        Assert.Equal(["Hatha", "Vinyasa"], result);
    }

    [Fact]
    public void TogglingASelectedChip_RemovesIt()
    {
        IReadOnlyList<string> result = ["placeholder"];
        var cut = Render<FlowChips>(p => p
            .Add(c => c.Options, ["Hatha", "Vinyasa"])
            .Add(c => c.Selected, ["Hatha"])
            .Add(c => c.SelectedChanged,
                EventCallback.Factory.Create<IReadOnlyList<string>>(this, s => result = s)));

        cut.FindAll(".chip")[0].Click();   // remove Hatha

        Assert.Empty(result);
    }
}

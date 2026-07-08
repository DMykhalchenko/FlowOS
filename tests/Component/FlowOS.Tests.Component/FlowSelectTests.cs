using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #1981 — on desktop FlowSelect opens a custom washi listbox (never the native OS popup); picking an
// option sets the value and marks the selection. The native <select> stays for touch.
public sealed class FlowSelectTests : FlowOSTestContext
{
    private string? _value = "b";

    private static readonly List<FlowSelectOption> Opts =
        [new("a", "Alpha"), new("b", "Bravo"), new("c", "Charlie")];

    // §4a form primitive (#2196): an optional field label lets a select self-label in a flat line-field
    // form (CreateSlot Дисципліна / Зал) without a per-page external-label wrapper.
    [Fact]
    public void Label_RendersFieldEyebrow()
    {
        var cut = Render<FlowSelect>(p => p
            .Add(c => c.Label, "Дисципліна")
            .Add(c => c.Options, Opts)
            .Add(c => c.Value, _value)
            .Add(c => c.ValueExpression, () => _value));

        Assert.Equal("Дисципліна", cut.Find(".fs-label").TextContent.Trim());
    }

    [Fact]
    public void NoLabel_RendersNoEyebrow()
    {
        var cut = Render<FlowSelect>(p => p
            .Add(c => c.Options, Opts)
            .Add(c => c.Value, _value)
            .Add(c => c.ValueExpression, () => _value));

        Assert.Empty(cut.FindAll(".fs-label"));
    }

    [Fact]
    public void Trigger_OpensListbox_AndPickingAnOption_SetsValue()
    {
        string? captured = null;
        var cut = Render<FlowSelect>(p => p
            .Add(c => c.Options, Opts)
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, v => captured = v))
            .Add(c => c.ValueExpression, () => _value));

        Assert.Single(cut.FindAll(".fs-native"));    // native <select> for touch
        Assert.Single(cut.FindAll(".fs-trigger"));   // desktop trigger
        Assert.Empty(cut.FindAll(".fs-list"));       // closed until clicked

        cut.Find(".fs-trigger").Click();
        Assert.Single(cut.FindAll(".fs-list"));       // the washi listbox, not the OS popup
        Assert.Equal(3, cut.FindAll(".fs-opt").Count);
        Assert.Single(cut.FindAll(".fs-opt--sel"));   // the current value is marked

        cut.FindAll(".fs-opt")[2].Click();            // pick Charlie
        Assert.Equal("c", captured);
        Assert.Empty(cut.FindAll(".fs-list"));         // closes on pick
    }

    [Fact]
    public void EmptyValue_ShowsPlaceholder()
    {
        var cut = Render<FlowSelect>(p => p
            .Add(c => c.Options, Opts)
            .Add(c => c.Value, (string?)null)
            .Add(c => c.Placeholder, "Оберіть")
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value));

        Assert.Contains("fs-value--empty", cut.Find(".fs-value").ClassList);
        Assert.Equal("Оберіть", cut.Find(".fs-value").TextContent.Trim());
    }
}

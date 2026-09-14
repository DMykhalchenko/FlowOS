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

    // #2766 — the placeholder belongs to the component, not to a page's Options list. A page that injected
    // «Оберіть …» as a real FlowSelectOption put it in the DESKTOP listbox too, where it showed up as an
    // actual, checkmarked choice (it matched the empty CurrentValue). The fix: FlowSelect renders the
    // placeholder as a NATIVE <option> (so the touch picker has a prompt and doesn't default to the first
    // real option) while the desktop listbox lists ONLY real options and marks none as selected.
    [Fact]
    public void Placeholder_IsNativeOptionOnly_NotACheckmarkedListboxRow()
    {
        var cut = Render<FlowSelect>(p => p
            .Add(c => c.Options, Opts)
            .Add(c => c.Value, (string?)null)
            .Add(c => c.Placeholder, "Оберіть")
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value));

        // Native <select>: a leading empty-value placeholder option, then the three real ones.
        var nativeOptions = cut.FindAll(".fs-native option");
        Assert.Equal(4, nativeOptions.Count);
        Assert.Equal(string.Empty, nativeOptions[0].GetAttribute("value"));
        Assert.Equal("Оберіть", nativeOptions[0].TextContent.Trim());

        // Desktop listbox: only the real options, and with nothing selected NONE is checkmarked — the
        // placeholder must never appear here as a fake, selected choice (the bug).
        cut.Find(".fs-trigger").Click();
        Assert.Equal(Opts.Count, cut.FindAll(".fs-opt").Count);
        Assert.Empty(cut.FindAll(".fs-opt--sel"));
        Assert.DoesNotContain("Оберіть", cut.Find(".fs-list").TextContent);
    }

    // #5606 — TrailingAction pins one extra row at the foot of the desktop listbox, always present when
    // set (not conditioned on Options being empty), styled distinctly from a real choice.
    [Fact]
    public void TrailingAction_RendersPinnedRowAtTheFootOfTheListbox()
    {
        var cut = Render<FlowSelect>(p => p
            .Add(c => c.Options, Opts)
            .Add(c => c.Value, _value)
            .Add(c => c.TrailingAction, new FlowSelectTrailingAction("+ Add teacher", () => Task.CompletedTask))
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".fs-trigger").Click();

        var rows = cut.FindAll(".fs-list > li");
        Assert.Equal(Opts.Count + 1, rows.Count);
        var action = rows[^1];
        Assert.Contains("fs-opt--action", action.ClassName);
        Assert.Equal("+ Add teacher", action.TextContent.Trim());
    }

    [Fact]
    public void TrailingAction_Click_InvokesCallback_AndClosesTheListbox_WithoutChangingValue()
    {
        string? captured = _value;
        var invoked = false;
        var cut = Render<FlowSelect>(p => p
            .Add(c => c.Options, Opts)
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, v => captured = v))
            .Add(c => c.TrailingAction, new FlowSelectTrailingAction("+ Add teacher", () => { invoked = true; return Task.CompletedTask; }))
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".fs-trigger").Click();
        cut.Find(".fs-opt--action").Click();

        Assert.True(invoked);
        Assert.Equal("b", captured);   // unchanged — the action is an act, not a selection
        Assert.Empty(cut.FindAll(".fs-list"));
    }

    [Fact]
    public void NoTrailingAction_RendersNoExtraRow()
    {
        var cut = Render<FlowSelect>(p => p
            .Add(c => c.Options, Opts)
            .Add(c => c.Value, _value)
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".fs-trigger").Click();

        Assert.Equal(Opts.Count, cut.FindAll(".fs-list > li").Count);
        Assert.Empty(cut.FindAll(".fs-opt--action"));
    }
}

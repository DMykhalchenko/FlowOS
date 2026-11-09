using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

// D52-K15 / K16 (board NeuControls): one component for each kind of control — the radio and the checkbox are native inputs in the
// pressed well (`.flow-well`, app.css) with a raised dot / tick; the component only decides what the markup is.
public sealed class FlowRadioTests : FlowOSTestContext
{
    [Fact]
    public void Radio_IsANativeRadio_InTheWell_AndCarriesTheCallersNameAndValue()
    {
        var cut = Render<FlowRadio>(p => p
            .Add(c => c.Checked, true)
            .AddUnmatched("name", "pay")
            .AddUnmatched("value", "now")
            .AddChildContent("<span>Pay now</span>"));

        var input = cut.Find("label.flow-radio input[type=radio]");
        Assert.Contains("flow-well--radio", input.ClassName);
        Assert.Equal("pay", input.GetAttribute("name"));
        Assert.Equal("now", input.GetAttribute("value"));
        Assert.True(input.HasAttribute("checked"));
        Assert.Contains("Pay now", cut.Find("label").TextContent);
    }

    [Fact]
    public void Radio_ClassGoesToTheLabel_SoAPageCanLayItsRowOut()
    {
        var cut = Render<FlowRadio>(p => p.Add(c => c.Class, "ev-pay-opt"));

        Assert.Contains("ev-pay-opt", cut.Find("label").ClassName);
        Assert.DoesNotContain("ev-pay-opt", cut.Find("input").ClassName);
    }

    [Fact]
    public void Radio_ChoosingItRaisesOnSelect()
    {
        var chosen = 0;
        var cut = Render<FlowRadio>(p => p.Add(c => c.OnSelect, () => chosen++));

        cut.Find("input").Change(true);

        Assert.Equal(1, chosen);
    }

    [Fact]
    public void Radio_Unavailable_IsDisabledAndMarkedOnTheLabel_NotFadedByOpacity()
    {
        var cut = Render<FlowRadio>(p => p.Add(c => c.Disabled, true));

        Assert.True(cut.Find("input").HasAttribute("disabled"));
        Assert.Contains("flow-radio-disabled", cut.Find("label").ClassName);
    }

    [Fact]
    public void Checkbox_IsANativeCheckbox_InTheSameWell_AndTogglesItsValue()
    {
        bool? now = null;
        var cut = Render<FlowCheckbox>(p => p
            .Add(c => c.Value, false)
            .Add(c => c.ValueChanged, v => now = v));

        var input = cut.Find("label.flow-checkbox input[type=checkbox]");
        Assert.Contains("flow-well--checkbox", input.ClassName);

        input.Change(true);

        Assert.True(now);
    }
}

// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K7 (board KeyStyleControls): the one stepper. A key at the end of its range is unavailable (disabled),
// never removed; the value sits flat between the keys and is announced politely.
public sealed class FlowStepperTests : FlowOSTestContext
{
    private IRenderedComponent<FlowStepper> RenderStepper(bool canDecrease = true, bool canIncrease = true, Action? onDecrease = null, Action? onIncrease = null)
        => Render<FlowStepper>(p => p
            .Add(c => c.Value, "12")
            .Add(c => c.DecreaseLabel, "Менше")
            .Add(c => c.IncreaseLabel, "Більше")
            .Add(c => c.CanDecrease, canDecrease)
            .Add(c => c.CanIncrease, canIncrease)
            .Add(c => c.OnDecrease, () => onDecrease?.Invoke())
            .Add(c => c.OnIncrease, () => onIncrease?.Invoke()));

    [Fact]
    public void Renders_TwoNamedKeys_AndTheValueBetweenThem()
    {
        var cut = RenderStepper();

        var keys = cut.FindAll("button.flow-stepper__key");
        Assert.Equal(2, keys.Count);
        Assert.Equal("Менше", keys[0].GetAttribute("aria-label"));
        Assert.Equal("Більше", keys[1].GetAttribute("aria-label"));
        Assert.Equal("12", cut.Find(".flow-stepper__value").TextContent.Trim());
        Assert.Equal("polite", cut.Find(".flow-stepper__value").GetAttribute("aria-live"));
    }

    [Fact]
    public void KeysRaiseTheirCallbacks()
    {
        int down = 0, up = 0;
        var cut = RenderStepper(onDecrease: () => down++, onIncrease: () => up++);

        var keys = cut.FindAll("button.flow-stepper__key");
        keys[0].Click();
        keys[1].Click();
        keys[1].Click();

        Assert.Equal(1, down);
        Assert.Equal(2, up);
    }

    [Fact]
    public void AtTheEndOfTheRange_TheKeyIsDisabled_NotRemoved()
    {
        var cut = RenderStepper(canDecrease: false, canIncrease: false);

        var keys = cut.FindAll("button.flow-stepper__key");
        Assert.Equal(2, keys.Count);
        Assert.All(keys, k => Assert.True(k.HasAttribute("disabled")));
    }

    // #14115 — with OnTyped the number is a field: a group of 30 is one entry. Without it nothing changes (the tests above).
    [Fact]
    public void WithOnTyped_TheNumberIsANamedField_ThatHandsOverWhatWasTyped()
    {
        string? typed = null;
        var cut = Render<FlowStepper>(p => p
            .Add(c => c.Value, "12").Add(c => c.DecreaseLabel, "Менше").Add(c => c.IncreaseLabel, "Більше")
            .Add(c => c.TypedLabel, "Місць").Add(c => c.Invalid, true).Add(c => c.OnTyped, (string? v) => typed = v));

        var field = cut.Find("input.flow-stepper__value");
        Assert.Equal(("Місць", "numeric", "true"), (field.GetAttribute("aria-label"), field.GetAttribute("inputmode"), field.GetAttribute("aria-invalid")));
        field.Change("30");
        Assert.Equal("30", typed);
    }
}

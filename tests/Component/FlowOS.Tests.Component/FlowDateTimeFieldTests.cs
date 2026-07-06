using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #2058 — the desktop datetime field must NOT fall back to the browser's unstyled native popover:
// the styled trigger opens a washi calendar popup, and picking a day composes the datetime-local value.
public sealed class FlowDateTimeFieldTests : FlowOSTestContext
{
    private string? _value = "2026-07-10T14:30";

    [Fact]
    public void Trigger_OpensPopup_AndPickingADay_ComposesValue_KeepingTheTime()
    {
        string? captured = null;
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, v => captured = v))
            .Add(c => c.ValueExpression, () => _value));

        // Both surfaces render — native for touch, the styled trigger for desktop (CSS chooses).
        Assert.Single(cut.FindAll(".dtf-native"));
        Assert.Single(cut.FindAll(".dtf-trigger"));
        Assert.Empty(cut.FindAll(".dtf-pop"));   // popup closed until the trigger is clicked

        cut.Find(".dtf-trigger").Click();
        Assert.Single(cut.FindAll(".dtf-pop"));  // the washi popup, not the native browser popover

        // Pick the 15th of the shown month (July 2026) → value recomposed, existing time (14:30) kept.
        var day = cut.FindAll(".dtf-day")
            .First(d => d.TextContent.Trim() == "15" && !d.ClassList.Contains("dtf-day--other"));
        day.Click();

        Assert.Equal("2026-07-15T14:30", captured);
    }

    [Fact]
    public void EmptyValue_ShowsPlaceholder_NotADate()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, (string?)null)
            .Add(c => c.Placeholder, "Оберіть дату")
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value));

        Assert.Contains("dtf-value--empty", cut.Find(".dtf-value").ClassList);
        Assert.Equal("Оберіть дату", cut.Find(".dtf-value").TextContent.Trim());
    }
}

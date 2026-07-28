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

    // #2826 — the popup closes on an outside click via a transparent backdrop, replacing the wrapper
    // @onfocusout whose blur-before-click race swallowed the first day click (the picker needed 2-3
    // clicks). The backdrop is present only while open; clicking it closes the popup.
    [Fact]
    public void OutsideClick_Backdrop_ClosesPopup()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value));

        Assert.Empty(cut.FindAll(".dtf-backdrop"));   // no catcher until open

        cut.Find(".dtf-trigger").Click();
        Assert.Single(cut.FindAll(".dtf-pop"));
        Assert.Single(cut.FindAll(".dtf-backdrop"));  // catcher present while open

        cut.Find(".dtf-backdrop").Click();
        Assert.Empty(cut.FindAll(".dtf-pop"));         // an outside click closed it
        Assert.Empty(cut.FindAll(".dtf-backdrop"));
    }

    // §4a form primitive (#2197): an optional field label lets a datetime field self-label in a flat
    // line-field form (Membership validity range) instead of an external FlowField wrapper.
    [Fact]
    public void Label_RendersFieldEyebrow()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Label, "Діє з")
            .Add(c => c.Value, _value)
            .Add(c => c.ValueExpression, () => _value));

        Assert.Equal("Діє з", cut.Find(".dtf-label").TextContent.Trim());
    }

    [Fact]
    public void NoLabel_RendersNoEyebrow()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, _value)
            .Add(c => c.ValueExpression, () => _value));

        Assert.Empty(cut.FindAll(".dtf-label"));
    }

    // §4a context-prefill (#2196): a calendar-entry field lifts to the --take-lo plane via .dtf-prefilled.
    [Fact]
    public void Prefilled_LiftsFieldToTonalPlane()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Prefilled, true)
            .Add(c => c.Value, _value)
            .Add(c => c.ValueExpression, () => _value));

        Assert.Single(cut.FindAll(".dtf.dtf-prefilled"));
    }

    // #2066 — the whole native field must open the picker, not just the calendar glyph: the picker
    // indicator is stretched to cover the entire input (inset: 0) and made transparent.
    [Fact]
    public void NativeField_PickerIndicator_CoversTheWholeField()
    {
        var css = ReadCss();
        var rule = System.Text.RegularExpressions.Regex.Match(
            css, @"\.dtf-native::-webkit-calendar-picker-indicator\s*\{(?<body>[^}]*)\}");

        Assert.True(rule.Success, "picker-indicator rule not found in FlowDateTimeField.razor.css");
        var body = rule.Groups["body"].Value;
        Assert.Contains("inset: 0", body);   // covers the whole field
        Assert.Contains("cursor: pointer", body);
    }

    private static string ReadCss()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!,
            "src", "Web", "FlowOS.Web", "Components", "Shared", "FlowDateTimeField.razor.css"));
    }

    // #2732 — TimeOnlyMode: the caller already fixed the date (a calendar day-click), so only the time
    // is still the person's to set. The native input becomes a plain time control, and the desktop
    // popup drops the calendar grid entirely — the date component of the bound value must not change.
    [Fact]
    public void TimeOnlyMode_NativeInputIsTimeType_AndCalendarGridIsAbsent()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.TimeOnlyMode, true)
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value));

        Assert.Equal("time", cut.Find(".dtf-native").GetAttribute("type"));

        cut.Find(".dtf-trigger").Click();
        Assert.Single(cut.FindAll(".dtf-pop"));
        Assert.Empty(cut.FindAll(".dtf-grid"));
        Assert.Empty(cut.FindAll(".dtf-cal-head"));
        // #3301 — the time control is now the deterministic 24h select-pair, not a native <input type=time>.
        Assert.Equal(2, cut.FindAll(".dtf-time-sel").Count);
    }

    // #3301 — the desktop popup's time control must be a deterministic 24h HH:MM select-pair, NEVER a
    // native <input type="time">: the native input renders 12h «03:00 PM» or 24h by the BROWSER's UI
    // locale (uncontrollable from markup — the lang attribute has no effect, verified live), which leaked
    // a 12h AM/PM spinner into our own washi popup on the class start/end fields (breaks the design
    // system + inconsistent with the 24h fields it sits under).
    [Fact]
    public void DesktopPopup_TimeControl_Is24hSelectPair_NotANativeTimeInput()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".dtf-trigger").Click();

        var selects = cut.FindAll(".dtf-time-sel");
        Assert.Equal(2, selects.Count);
        // no native time input anywhere in the popup — that is the whole point.
        Assert.DoesNotContain("type=\"time\"", cut.Find(".dtf-pop").OuterHtml);
        // the hour select offers a full 24h range (00..23), so 24h is structural, not locale-dependent.
        var hourOptions = selects[0].QuerySelectorAll("option");
        Assert.Equal(24, hourOptions.Length);
        Assert.Equal("00", hourOptions[0].TextContent.Trim());
        Assert.Equal("23", hourOptions[23].TextContent.Trim());
        Assert.Equal(60, selects[1].QuerySelectorAll("option").Length);
    }

    [Fact]
    public void DesktopPopup_ChangingTheHourSelect_RecomposesValue_KeepingDateAndMinutes()
    {
        string? captured = null;
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, _value)   // 2026-07-10T14:30
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, v => captured = v))
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".dtf-trigger").Click();
        cut.FindAll(".dtf-time-sel")[0].Change("09");

        Assert.Equal("2026-07-10T09:30", captured);
    }

    [Fact]
    public void DesktopPopup_ChangingTheMinuteSelect_RecomposesValue_KeepingDateAndHours()
    {
        string? captured = null;
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, _value)   // 2026-07-10T14:30
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, v => captured = v))
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".dtf-trigger").Click();
        cut.FindAll(".dtf-time-sel")[1].Change("05");

        Assert.Equal("2026-07-10T14:05", captured);
    }

    [Fact]
    public void TimeOnlyMode_ChangingTheNativeInput_KeepsTheDate_ChangesOnlyTheTime()
    {
        string? captured = null;
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.TimeOnlyMode, true)
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, v => captured = v))
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".dtf-native").Change("09:15");

        Assert.Equal("2026-07-10T09:15", captured);
    }

    // #3327 — the popup month header must render an actual month name, never the literal "LLLL yyyy":
    // "LLLL" is an ICU standalone-month token, not a .NET format specifier, so .NET copied it verbatim.
    // Culture-independent by construction — the literal token appears in every culture when the bug is present.
    [Fact]
    public void MonthHeader_RendersMonthName_NotTheLiteralFormatToken()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, _value)   // 2026-07-10T14:30 → popup opens on July 2026
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".dtf-trigger").Click();

        var header = cut.Find(".dtf-month").TextContent.Trim();
        Assert.DoesNotContain("LLLL", header);
        Assert.Contains("2026", header);
        // the nominative standalone month name for the running culture (en: "July", uk: "липень").
        Assert.Contains(
            System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.MonthNames[6], header);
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

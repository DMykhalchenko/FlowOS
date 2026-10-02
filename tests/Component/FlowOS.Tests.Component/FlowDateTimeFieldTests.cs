using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2058 — the desktop datetime field must NOT fall back to the browser's unstyled native popover:
// the styled trigger opens a washi calendar popup, and picking a day composes the datetime-local value.
public sealed class FlowDateTimeFieldTests : FlowOSTestContext
{
    private string? _value = "2026-07-10T14:30";

    // #6608 — a caller that CLEARS the value (a cloned class opens with no date) must clear what the control
    // shows too. Before this it kept drawing the date it had last held over a value that was empty — a form
    // that looked filled in and refused to save. The positive half (the date is drawn while a value is set)
    // is what makes the cleared state mean anything.
    [Fact]
    public void ClearingTheValue_ShowsThePlaceholder_NotTheLastDate()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, "2026-07-10T14:30")
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value)
            .Add(c => c.DateOnlyMode, true)
            .Add(c => c.Placeholder, "Pick a date"));

        Assert.Contains("2026", cut.Find(".dtf-value").TextContent);

        cut.Render(p => p
            .Add(c => c.Value, string.Empty)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value)
            .Add(c => c.DateOnlyMode, true)
            .Add(c => c.Placeholder, "Pick a date"));

        Assert.Equal("Pick a date", cut.Find(".dtf-value").TextContent.Trim());
        Assert.Contains("dtf-value--empty", cut.Find(".dtf-value").ClassName);
    }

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

    // #3943 — TimeOnlyMode: the caller already fixed the date (a calendar day-click), so only the time
    // is still the person's to set. It renders FlowTimeField (guaranteed 24h select-pair) on every form
    // factor — no native input[type=time] (whose 12h/24h form follows the browser's UI locale) and no
    // calendar+time popup at all.
    [Fact]
    public void TimeOnlyMode_RendersFlowTimeField_NoNativeTimeInput_NoCalendarPopup()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.TimeOnlyMode, true)
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value));

        Assert.Empty(cut.FindAll(".dtf-native"));
        Assert.Empty(cut.FindAll(".dtf-trigger"));
        Assert.Empty(cut.FindAll(".dtf-pop"));
        Assert.Empty(cut.FindAll(".dtf-grid"));
        Assert.Empty(cut.FindAll(".dtf-cal-head"));
        Assert.DoesNotContain("type=\"time\"", cut.Markup);
        // #3421/#3301 — the deterministic 24h picker, FlowTimeField's own markup (#6827: one trigger).
        Assert.Single(cut.FindAll(".ftf-trigger"));
        Assert.Empty(cut.FindAll(".ftf select"));
    }

    // #3943 — FlowTimeField's hour/minute halves carry aria-labels from HourLabel/MinuteLabel; FlowDateTimeField
    // passes its own localized hours/minutes labels down so a screen-reader user never meets an unlabeled pair.
    [Fact]
    public void TimeOnlyMode_SelectsCarryAccessibleHourAndMinuteLabels()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.TimeOnlyMode, true)
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".ftf-trigger").Click();
        var halves = cut.FindAll(".ftf-half");
        Assert.False(string.IsNullOrWhiteSpace(halves[0].GetAttribute("aria-label")));
        Assert.False(string.IsNullOrWhiteSpace(halves[1].GetAttribute("aria-label")));
        Assert.NotEqual(halves[0].GetAttribute("aria-label"), halves[1].GetAttribute("aria-label"));
    }

    // #3943 — the shared .dtf-invalid rule targets .dtf-native/.dtf-trigger, neither of which
    // TimeOnlyMode renders, so the rose error underline must reach FlowTimeField via its Class param.
    private sealed class TimeOnlyModel
    {
        [Required(ErrorMessage = "Time is required")]
        public string? Start { get; set; }
    }

    [Fact]
    public void TimeOnlyMode_InsideEditForm_InvalidField_TonesTheTriggerRose()
    {
        var model = new TimeOnlyModel();
        var cut = Render<EditForm>(p => p
            .Add(x => x.Model, model)
            .Add(x => x.ChildContent, _ => (RenderFragment)(builder =>
            {
                builder.OpenComponent<DataAnnotationsValidator>(0);
                builder.CloseComponent();
                builder.OpenComponent<FlowDateTimeField>(1);
                builder.AddAttribute(2, "TimeOnlyMode", true);
                builder.AddAttribute(3, "Value", model.Start);
                builder.AddAttribute(4, "ValueChanged", EventCallback.Factory.Create<string?>(this, v => model.Start = v));
                builder.AddAttribute(5, "ValueExpression", (Expression<Func<string?>>)(() => model.Start));
                builder.CloseComponent();
            })));

        Assert.DoesNotContain("dtf-time-invalid", cut.Find(".ftf").ClassList);   // no validation until it runs

        cut.Find("form").Submit();   // Required(Start) fails — Value stays null

        Assert.Contains("dtf-time-invalid", cut.Find(".ftf").ClassList);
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

    // #5606 — MinuteStep trims the native minute listbox (the owner found the full 60-row list too tall
    // to open comfortably); a native <select>'s open listbox cannot be height-capped by CSS, so this is
    // the implementable fix.
    [Fact]
    public void MinuteStep_TrimsTheMinuteSelectToTheSteppedValues()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, _value)   // 2026-07-10T14:30 — :30 is on-grid for a 5-step
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.MinuteStep, 5)
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".dtf-trigger").Click();

        var minuteOptions = cut.FindAll(".dtf-time-sel")[1].QuerySelectorAll("option");
        Assert.Equal(12, minuteOptions.Length);
        Assert.All(minuteOptions, o => Assert.Equal(0, int.Parse(o.GetAttribute("value")!) % 5));
    }

    // A minute the stored value already holds, but the step cannot represent (e.g. :37 under step 5),
    // must still display and round-trip — the step trims the OPTION list, it never rounds a value
    // already held.
    [Fact]
    public void MinuteStep_PreservesAnOffGridStoredMinute()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, "2026-07-10T14:37")
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.MinuteStep, 5)
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".dtf-trigger").Click();

        var minuteOptions = cut.FindAll(".dtf-time-sel")[1].QuerySelectorAll("option");
        Assert.Equal(13, minuteOptions.Length);   // the usual 12 stepped rows + the off-grid :37
        var selected = Assert.Single(minuteOptions, o => o.HasAttribute("selected"));
        Assert.Equal("37", selected.GetAttribute("value"));
    }

    [Fact]
    public void TimeOnlyMode_PickingFromTheFlowTimeFieldGrids_KeepsTheDate_ChangesOnlyTheTime()
    {
        string? captured = null;
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.TimeOnlyMode, true)
            .Add(c => c.Value, _value)   // 2026-07-10T14:30
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, v => captured = v))
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".ftf-trigger").Click();
        cut.FindAll(".ftf-cell").First(c => c.TextContent == "09").Click();
        cut.FindAll(".ftf-cell").First(c => c.TextContent == "15").Click();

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

    // #5260 — with no value bound, the popup used to open on `DateTime.Now`, the PROCESS clock, instead
    // of the studio's. On a real host the two agree almost always (three hours a day in the container,
    // never on a dev machine in Kyiv), so a test tied to the real wall clock would stay green while the
    // defect shipped — same trap as #5253's WeekGrid regression and FlowCardTests' sibling fix. Fixing
    // the studio clock to an instant that crosses the UTC/Kyiv midnight boundary, and asserting against
    // that fixed month/day rather than "whatever today happens to be", makes the bug fail loudly: the
    // old code would open on the real current month, not November 2030.
    [Fact]
    public void EmptyValue_OpensOnStudioToday_NotTheProcessClockToday()
    {
        var studioMidnightPassed = new DateTimeOffset(2030, 11, 14, 22, 30, 0, TimeSpan.Zero); // 00:30 Kyiv, Nov 15
        var studioClock = new FlowOS.Web.Scheduling.StudioTime(
            new ConfigurationBuilder().Build(), new FixedClock(studioMidnightPassed));

        // Last registration wins, so this replaces the suite-wide StudioTime for this test only.
        Services.AddSingleton(studioClock);

        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, (string?)null)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".dtf-trigger").Click();

        var header = cut.Find(".dtf-month").TextContent.Trim();
        Assert.Contains("2030", header);
        Assert.Contains(System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.MonthNames[10], header);

        var todayCells = cut.FindAll(".dtf-day--today");
        Assert.Single(todayCells);
        Assert.Equal("15", todayCells[0].TextContent.Trim());
    }
}

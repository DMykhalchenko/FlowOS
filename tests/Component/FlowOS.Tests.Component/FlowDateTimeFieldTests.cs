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
// the styled trigger opens a washi calendar popup, and picking a day composes the "yyyy-MM-ddTHH:mm" value.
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

        Assert.Contains("10", cut.Find(".dtf-value").TextContent);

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

        // One surface on every width (D47-P1): the styled trigger; no native input.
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

        Assert.Empty(cut.FindAll(".dtf-trigger"));
        Assert.Empty(cut.FindAll(".dtf-pop"));
        Assert.Empty(cut.FindAll(".dtf-grid"));
        Assert.Empty(cut.FindAll(".dtf-cal-head"));
        Assert.DoesNotContain("type=\"time\"", cut.Markup);
        // #3421/#3301 — the deterministic 24h picker, FlowTimeField's own markup (#6827: one trigger).
        Assert.Single(cut.FindAll(".ftf-trigger"));
        Assert.Empty(cut.FindAll(".ftf select"));
    }

    // #3943 — FlowTimeField's sheet is a labelled dialog and its three parts of the day and its chips are named buttons; a screen-reader user never meets an unlabeled control.
    [Fact]
    public void TimeOnlyMode_TheSheetIsNamed_AndItsPartsOfTheDayAreButtons()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.TimeOnlyMode, true)
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".ftf-trigger").Click();

        var periods = cut.FindAll(".ftf-period");
        Assert.Equal(3, periods.Count);
        Assert.All(periods, b => Assert.False(string.IsNullOrWhiteSpace(b.TextContent)));
        Assert.Equal(3, periods.Select(b => b.TextContent).Distinct().Count());
        Assert.All(cut.FindAll(".ftf-chip"), b => Assert.False(string.IsNullOrWhiteSpace(b.TextContent)));
    }

    // #3943 — the shared .dtf-invalid rule targets .dtf-trigger, which
    // TimeOnlyMode does not render, so the rose error underline must reach FlowTimeField via its Class param.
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
    public void Field_RendersNoNativeDateOrTimeInput_Closed_Or_Open()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value));

        Assert.Empty(cut.FindAll("input[type=datetime-local], input[type=date], input[type=time]"));
        cut.Find(".dtf-trigger").Click();

        Assert.Empty(cut.FindAll("input[type=datetime-local], input[type=date], input[type=time], select"));
    }

    [Fact]
    public void Popup_TimeControl_IsTheFlowTimeField_NotASelectPair()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".dtf-trigger").Click();

        Assert.Single(cut.FindAll(".dtf-pop .ftf-trigger"));
        Assert.Empty(cut.FindAll(".dtf-time-sel"));
    }

    [Fact]
    public void Popup_PickingFromTheFlowTimeFieldGrids_RecomposesValue_KeepingTheDate()
    {
        string? captured = null;
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, _value)   // 2026-07-10T14:30
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, v => captured = v))
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".dtf-trigger").Click();
        cut.Find(".dtf-pop .ftf-trigger").Click();
        cut.FindAll(".ftf-period")[0].Click();
        cut.FindAll(".ftf-chip").First(c => c.TextContent == "09:15").Click();
        cut.Find(".ftf-done").Click();

        Assert.Equal("2026-07-10T09:15", captured);
    }

    [Fact]
    public void TimeOnlyMode_PickingFromTheFlowTimeFieldChips_KeepsTheDate_ChangesOnlyTheTime()
    {
        string? captured = null;
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.TimeOnlyMode, true)
            .Add(c => c.Value, _value)   // 2026-07-10T14:30
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, v => captured = v))
            .Add(c => c.ValueExpression, () => _value));

        cut.Find(".ftf-trigger").Click();
        cut.FindAll(".ftf-period")[0].Click();
        cut.FindAll(".ftf-chip").First(c => c.TextContent == "09:15").Click();
        cut.Find(".ftf-done").Click();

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

    // D47-P5 — the field reads «пт, 16 жовтня»: weekday, day, month; the year only when it is not this year.
    [Fact]
    public void Trigger_ShowsWeekdayDayAndMonth_AndTheYearOnlyWhenItIsNotThisYear()
    {
        var thisYear = Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>().Today.Year;
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, $"{thisYear}-07-10T14:30")
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value)
            .Add(c => c.DateOnlyMode, true));

        var shown = cut.Find(".dtf-value").TextContent;
        Assert.Contains("10", shown);
        Assert.DoesNotContain(thisYear.ToString(), shown);

        cut.Render(p => p
            .Add(c => c.Value, $"{thisYear + 2}-07-10T14:30")
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value)
            .Add(c => c.DateOnlyMode, true));

        Assert.Contains((thisYear + 2).ToString(), cut.Find(".dtf-value").TextContent);
    }

    // D47-P2 — Сьогодні · Завтра · the nearest Saturday, one press each.
    [Fact]
    public void Popup_OffersTodayTomorrowAndTheNearestSaturday_AsOnePressDayPicks()
    {
        string? captured = null;
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, "2026-07-10T14:30")
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, v => captured = v))
            .Add(c => c.ValueExpression, () => _value)
            .Add(c => c.DateOnlyMode, true));
        cut.Find(".dtf-trigger").Click();

        var chips = cut.FindAll(".dtf-chip");
        Assert.Equal(3, chips.Count);

        var today = DateOnly.FromDateTime(Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>().Today);
        chips[1].Click();   // Завтра
        Assert.StartsWith(today.AddDays(1).ToString("yyyy-MM-dd"), captured);

        cut.Find(".dtf-trigger").Click();
        cut.FindAll(".dtf-chip")[2].Click();   // the nearest Saturday
        Assert.Equal(DayOfWeek.Saturday, DateOnly.ParseExact(captured![..10], "yyyy-MM-dd").DayOfWeek);
        Assert.True(DateOnly.ParseExact(captured![..10], "yyyy-MM-dd") > today);
    }

    [Fact]
    public void Popup_Chips_ObeyMin_LikeTheDayCellsDo()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, "2026-07-10T14:30")
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value)
            .Add(c => c.DateOnlyMode, true)
            .Add(c => c.Min, DateTime.Now.AddYears(5).ToString("yyyy-MM-ddTHH:mm")));
        cut.Find(".dtf-trigger").Click();

        Assert.All(cut.FindAll(".dtf-chip"), c => Assert.True(c.HasAttribute("disabled")));
    }

    // D47-P2 — a past day is struck through, not hidden, and still a real cell.
    [Fact]
    public void Popup_PastDays_AreMarkedForStrikeThrough_NotRemoved()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, "2020-07-10T14:30")
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value)
            .Add(c => c.DateOnlyMode, true));
        cut.Find(".dtf-trigger").Click();

        Assert.Equal(42, cut.FindAll(".dtf-day").Count);
        Assert.All(cut.FindAll(".dtf-day"), d => Assert.Contains("dtf-day--past", d.ClassName));
    }

    // D47-P5 — the weekday is part of the field: «пт, 16 жовтня», not just «16 жовтня». 2026-07-10 is a Friday.
    [Fact]
    public void Trigger_CarriesTheWeekday()
    {
        var thisYear = Services.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>().Today.Year;
        var date = new DateTime(thisYear, 7, 10);
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, date.ToString("yyyy-MM-ddTHH:mm"))
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value)
            .Add(c => c.DateOnlyMode, true));

        var weekday = date.ToString("ddd", System.Globalization.CultureInfo.CurrentCulture);
        Assert.StartsWith(weekday, cut.Find(".dtf-value").TextContent.Trim());
    }

    // D47-P5 — the week starts on Monday in every language, English included (an en-US calendar starts on Sunday).
    [Theory]
    [InlineData("en-US")]
    [InlineData("en-GB")]
    [InlineData("uk-UA")]
    public void Calendar_StartsOnMonday_InEveryLanguage(string culture)
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);
        try
        {
            var cut = Render<FlowDateTimeField>(p => p
                .Add(c => c.Value, "2026-07-10T14:30")
                .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
                .Add(c => c.ValueExpression, () => _value)
                .Add(c => c.DateOnlyMode, true));
            cut.Find(".dtf-trigger").Click();

            var names = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedDayNames;
            Assert.Equal(names[(int)DayOfWeek.Monday], cut.FindAll(".dtf-dow")[0].TextContent.Trim());
            Assert.Equal(names[(int)DayOfWeek.Sunday], cut.FindAll(".dtf-dow")[6].TextContent.Trim());
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    // D47-P2 (#12776): the dot is drawn from ONE read per month shown. The value sits in July 2026, so the first read is July; a month paged to and back is not asked again.
    [Fact]
    public async Task ADayWithAClassInTheHall_GetsADot_AndEachShownMonthIsReadOnce()
    {
        var asked = new List<DateOnly>();
        Task<IReadOnlySet<DateOnly>> Loader(DateOnly month)
        {
            asked.Add(month);
            IReadOnlySet<DateOnly> days = month.Month == 7
                ? new HashSet<DateOnly> { new(2026, 7, 14), new(2026, 7, 21) }
                : new HashSet<DateOnly> { new(2026, 8, 3) };
            return Task.FromResult(days);
        }

        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value)
            .Add(c => c.BusyDaysLoader, Loader));

        await cut.Find(".dtf-trigger").ClickAsync(new());

        Assert.Equal([new DateOnly(2026, 7, 1)], asked);
        Assert.Equal(["14", "21"], DottedDays(cut));
        Assert.Contains("dtf-legend", cut.Markup);

        await cut.FindAll(".dtf-nav")[1].ClickAsync(new());
        Assert.Equal([new DateOnly(2026, 7, 1), new DateOnly(2026, 8, 1)], asked);
        Assert.Equal(["3"], DottedDays(cut));

        await cut.FindAll(".dtf-nav")[0].ClickAsync(new());
        Assert.Equal(2, asked.Count);
        Assert.Equal(["14", "21"], DottedDays(cut));
    }

    // The mark is advice: a read that fails draws no dot and the field still picks a day.
    [Fact]
    public async Task AFailedRead_DrawsNoDot_AndTheDayCanStillBePicked()
    {
        string? captured = null;
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, v => captured = v))
            .Add(c => c.ValueExpression, () => _value)
            .Add(c => c.BusyDaysLoader, _ => throw new InvalidOperationException("the hall could not be read")));

        await cut.Find(".dtf-trigger").ClickAsync(new());

        Assert.Empty(cut.FindAll(".dtf-dot:not(.dtf-dot--legend)"));
        await cut.FindAll(".dtf-day").First(d => d.TextContent.Trim() == "15" && !d.ClassList.Contains("dtf-day--other")).ClickAsync(new());
        Assert.Equal("2026-07-15T14:30", captured);
    }

    // Without a loader nothing changes: no dot, no legend, no read — what every other caller of the field sees.
    [Fact]
    public async Task WithNoLoader_NoDotAndNoLegendIsDrawn()
    {
        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value));

        await cut.Find(".dtf-trigger").ClickAsync(new());

        Assert.Empty(cut.FindAll(".dtf-dot"));
        Assert.Empty(cut.FindAll(".dtf-legend"));
    }

    // A day of another month shown in the grid's first or last row is not dotted: only the shown month was read.
    [Fact]
    public async Task OnlyDaysOfTheShownMonthAreDotted()
    {
        Task<IReadOnlySet<DateOnly>> Loader(DateOnly month) =>
            Task.FromResult<IReadOnlySet<DateOnly>>(new HashSet<DateOnly> { new(2026, 6, 30), new(2026, 7, 14), new(2026, 8, 1) });

        var cut = Render<FlowDateTimeField>(p => p
            .Add(c => c.Value, _value)
            .Add(c => c.ValueChanged, EventCallback.Factory.Create<string?>(this, _ => { }))
            .Add(c => c.ValueExpression, () => _value)
            .Add(c => c.BusyDaysLoader, Loader));

        await cut.Find(".dtf-trigger").ClickAsync(new());

        Assert.Equal(["14"], DottedDays(cut));
    }

    private static string[] DottedDays(IRenderedComponent<FlowDateTimeField> cut) =>
        [.. cut.FindAll(".dtf-day").Where(d => d.QuerySelector(".dtf-dot") is not null).Select(d => d.TextContent.Trim())];
}

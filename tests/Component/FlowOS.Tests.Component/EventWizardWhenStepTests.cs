// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #7317 step 2 — the body of «Коли»: it draws the model and writes the person's choices back into it; the rules are the model's (EventWizardModelTests).
public sealed class EventWizardWhenStepTests : FlowOSTestContext
{
    // A Wednesday, so the strip has two past days before it and four after.
    private static readonly DateOnly Today = new(2026, 10, 14);

    // The strip, the start and the length of a class that does not pick days: a REQUEST to a studio is one class in one window (D21-O3), so it keeps the strip of the week.
    private EventWizardModel _model = StripModel();
    private int _changes;

    private static EventWizardModel StripModel()
    {
        var model = EventWizardModel.CreateDefault(new DateTime(2026, 10, 14, 17, 25, 0));
        model.SetRequestedStudio(Guid.NewGuid(), "Студія");
        return model;
    }

    private IRenderedComponent<EventWizardWhenStep> RenderStep(params WhenError[] errors) =>
        Render<EventWizardWhenStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Today, Today)
            .Add(x => x.Errors, errors)
            .Add(x => x.OnChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => _changes++)));

    private static IReadOnlyList<AngleSharp.Dom.IElement> Items(IRenderedComponent<EventWizardWhenStep> cut, int group) =>
        [.. cut.FindAll(".seg")[group].QuerySelectorAll(".seg-item")];

    [Fact]
    public void TheStripIsTheWeekOfToday_MondayToSunday_WithTheChosenDayOnAndThePastDaysOff()
    {
        var cut = RenderStep();

        var days = cut.FindAll(".wzw-day:not(.wzw-day--other)");
        Assert.Equal(7, days.Count);
        Assert.Equal("true", days[2].GetAttribute("aria-checked"));
        Assert.Equal(["false", "false", "true", "false", "false", "false", "false"], days.Select(d => d.GetAttribute("aria-checked")!).ToArray());
        Assert.Equal([true, true, false, false, false, false, false], days.Select(d => d.HasAttribute("disabled")).ToArray());
        Assert.Equal("radiogroup", cut.Find(".wzw-strip").GetAttribute("role"));
    }

    [Fact]
    public void PickingADay_MovesTheModelsDate_AndKeepsTheTimeAndDuration()
    {
        var cut = RenderStep();

        cut.FindAll(".wzw-day:not(.wzw-day--other)")[5].Click();

        Assert.Equal(new DateOnly(2026, 10, 17), _model.Date);
        Assert.Equal(new TimeOnly(18, 0), _model.Start);
        Assert.Equal(1, _changes);
    }

    [Fact]
    public async Task AnotherDate_OpensThePicker_NotANativeInput_AndTakesTheDayPicked()
    {
        var cut = RenderStep();
        Assert.Empty(cut.FindAll(".dtf-trigger"));

        cut.Find(".wzw-day--other").Click();
        Assert.Empty(cut.FindAll("input[type=date]"));
        await cut.Find(".dtf-trigger").ClickAsync(new());
        await cut.FindAll(".dtf-nav")[1].ClickAsync(new());
        await cut.FindAll(".dtf-day").First(d => d.TextContent.Trim() == "3" && !d.ClassList.Contains("dtf-day--other")).ClickAsync(new());

        Assert.Equal(new DateOnly(2026, 11, 3), _model.Date);
        Assert.Equal(new TimeOnly(18, 0), _model.Start);
        Assert.Equal("true", cut.Find(".wzw-day--other").GetAttribute("aria-checked"));
        Assert.All(cut.FindAll(".wzw-day:not(.wzw-day--other)"), d => Assert.Equal("false", d.GetAttribute("aria-checked")));
    }

    [Fact]
    public async Task AnotherDate_DotsTheDaysTheHostSaysTheHallIsBusy_AndAsksForTheShownMonth()
    {
        var asked = new List<DateOnly>();
        var cut = Render<EventWizardWhenStep>(p => p
            .Add(c => c.Model, _model)
            .Add(c => c.Today, new DateOnly(2026, 10, 14))
            .Add(c => c.OnChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => { }))
            .Add(c => c.BusyDaysLoader, month =>
            {
                asked.Add(month);
                return Task.FromResult<IReadOnlySet<DateOnly>>(new HashSet<DateOnly> { new(2026, 10, 21) });
            }));

        cut.Find(".wzw-day--other").Click();
        await cut.Find(".dtf-trigger").ClickAsync(new());

        Assert.Equal([new DateOnly(2026, 10, 1)], asked);
        Assert.Equal(["21"], cut.FindAll(".dtf-day").Where(d => d.QuerySelector(".dtf-dot") is not null).Select(d => d.TextContent.Trim()).ToArray());
    }

    [Fact]
    public void TheDuration_IsFourSegments_WithTheModelsOneOn_AndTheRangeBesideTheLabel()
    {
        _model.DurationMinutes = 75;

        var cut = RenderStep();

        var items = Items(cut, 0);
        Assert.Equal(["45 min", "60 min", "75 min", "90 min"], items.Select(i => i.TextContent.Trim()).ToArray());
        Assert.Equal("true", items[2].GetAttribute("aria-checked"));
        Assert.Equal("18:00 – 19:15", cut.Find(".wzw-range").TextContent);
    }

    [Fact]
    public void AClassOfSeveralParts_ShowsTheSumAndTheReason_AndNoLengthToChoose()
    {
        _model = EventWizardModel.CreateDefault(new DateTime(2026, 10, 14, 17, 25, 0));
        _model.Discipline = "Vinyasa";
        Assert.Empty(RenderStep().FindAll(".wzw-parts-length"));

        _model.AddPart(new WizardPart("Meditation", null, 30));
        var cut = RenderStep();

        Assert.Equal("90", new string([.. cut.Find(".wzw-parts-total").TextContent.Where(char.IsDigit)]));
        Assert.Single(cut.FindAll(".wzw-parts-reason"));
        Assert.DoesNotContain(cut.FindAll(".seg-item"), item => item.TextContent.Contains("75", StringComparison.Ordinal));
    }

    [Fact]
    public void PickingADuration_WritesItToTheModel_AndMovesTheRange()
    {
        var cut = RenderStep();

        Items(cut, 0)[3].Click();

        Assert.Equal(90, _model.DurationMinutes);
        Assert.Equal("18:00 – 19:30", cut.Find(".wzw-range").TextContent);
    }

    [Fact]
    public void ARangePastMidnight_SaysTheNextDay()
    {
        _model.Start = new TimeOnly(23, 30);
        _model.DurationMinutes = 90;

        var cut = RenderStep();

        Assert.Contains("(next day)", cut.Find(".wzw-range").TextContent);
    }

    [Fact]
    public void EachRefusal_SitsUnderItsOwnField()
    {
        var cut = RenderStep(WhenError.StartInPast);

        var alerts = cut.FindAll(".wzw-err").Select(e => e.TextContent).ToArray();
        Assert.Equal(["The start has already passed. Pick a later time."], alerts);
        Assert.All(cut.FindAll(".wzw-err"), e => Assert.Equal("alert", e.GetAttribute("role")));
    }

    [Fact]
    public void NoRefusal_NoMessage()
    {
        Assert.Empty(RenderStep().FindAll(".wzw-err"));
    }

    // #7431 S6b: the studio confirms ONE class, so a request picks no days and keeps the strip.
    [Fact]
    public void ForARequest_NoCalendarIsOffered_AndTheStripStays()
    {
        var cut = RenderStep();

        Assert.Empty(cut.FindAll(".wzdy-cal"));
        Assert.Empty(cut.FindAll(".wzdy-pill"));
        Assert.NotEmpty(cut.FindAll(".wzw-strip"));
    }

    // ── D52-G1: a NEW class picks its days (boards EventWhenDays / DeskEventWhenDays) ──

    private readonly EventWizardModel _picking = EventWizardModel.CreateDefault(new DateTime(2026, 10, 14, 17, 25, 0));

    private IRenderedComponent<EventWizardWhenStep> RenderPicking(params WhenError[] errors) =>
        Render<EventWizardWhenStep>(p => p
            .Add(x => x.Model, _picking)
            .Add(x => x.Today, Today)
            .Add(x => x.Errors, errors)
            .Add(x => x.OnChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => _changes++)));

    private static AngleSharp.Dom.IElement Cell(IRenderedComponent<EventWizardWhenStep> cut, int month, int day) =>
        cut.FindAll(".wzdy-month")[month].QuerySelectorAll(".wzdy-cellbox button").First(b => b.TextContent.Trim() == day.ToString());

    [Fact]
    public void ANewClass_DrawsTheWeekdayPills_TheSpanChips_AndTwoMonthsOfDays_NotTheStrip()
    {
        var cut = RenderPicking();

        Assert.Equal(["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"], cut.FindAll(".wzdy-pill").Select(b => b.TextContent.Trim()).ToArray());
        Assert.Equal(["Once", "4 weeks", "6 weeks", "3 months", "Date…"], cut.FindAll(".wzdy-chip").Select(b => b.TextContent.Trim()).ToArray());
        Assert.Equal(["October 2026", "November 2026"], cut.FindAll(".wzdy-month-title").Select(t => t.TextContent.Trim()).ToArray());
        Assert.Empty(cut.FindAll(".wzw-strip"));
        Assert.Empty(cut.FindAll("input[type=date]"));
    }

    [Fact]
    public void BeforeAnyTouch_TheDayTheFormOpenedOn_IsMarked_AndTodayHasItsRing()
    {
        var cut = RenderPicking();

        var today = Cell(cut, 0, 14);
        Assert.Equal("true", today.GetAttribute("aria-pressed"));
        Assert.Contains("wzdy-cell--today", today.ClassName);
        Assert.Equal("1", cut.Find(".wzdy-count-n").TextContent.Trim());
    }

    [Fact]
    public void ThePastDaysOfTheMonth_ArePale_AndCannotBeTapped()
    {
        var cut = RenderPicking();

        Assert.True(Cell(cut, 0, 13).HasAttribute("disabled"));
        Assert.Contains("wzdy-cell--past", Cell(cut, 0, 13).ClassName);
        Assert.False(Cell(cut, 0, 15).HasAttribute("disabled"));
    }

    [Fact]
    public void AWeekdayAndAFourWeekSpan_MarkEveryOneOfThatWeekday_AndTheCountSaysHowMany()
    {
        var cut = RenderPicking();

        cut.FindAll(".wzdy-pill")[2].Click();                   // Wed
        cut.FindAll(".wzdy-chip")[1].Click();                   // 4 weeks

        Assert.Equal("true", Cell(cut, 0, 21).GetAttribute("aria-pressed"));
        Assert.Equal("true", Cell(cut, 0, 28).GetAttribute("aria-pressed"));
        Assert.Equal("true", Cell(cut, 1, 11).GetAttribute("aria-pressed"));
        Assert.Equal("false", Cell(cut, 0, 15).GetAttribute("aria-pressed"));
        Assert.Equal("5", cut.Find(".wzdy-count-n").TextContent.Trim());
        Assert.Contains("Wed", cut.Find(".wzdy-count-text").TextContent);
        Assert.Contains("14 Oct", cut.Find(".wzdy-count-sub").TextContent);
        Assert.Contains("11 Nov", cut.Find(".wzdy-count-sub").TextContent);
        Assert.Equal(new DateOnly(2026, 10, 14), _picking.Date);
    }

    // D52-G1a (owner 22.11, #11174) — the pills follow the calendar: a day tapped in it lights the pill of its weekday, and the counter names that weekday.
    [Fact]
    public void ATapOnADay_LightsThePillOfItsWeekday_AndTheCounterNamesIt_AndNothingIsLitBeforeTheFirstTouch()
    {
        var cut = RenderPicking();
        Assert.All(cut.FindAll(".wzdy-pill"), pill => Assert.Equal("false", pill.GetAttribute("aria-pressed")));

        cut.FindAll(".wzdy-pill")[2].Click();                   // Wed
        cut.FindAll(".wzdy-chip")[1].Click();                   // 4 weeks
        Assert.Equal("false", cut.FindAll(".wzdy-pill")[5].GetAttribute("aria-pressed"));

        Cell(cut, 0, 17).Click();                               // a Saturday, by hand

        Assert.Equal("true", cut.FindAll(".wzdy-pill")[5].GetAttribute("aria-pressed"));
        Assert.Equal("true", cut.FindAll(".wzdy-pill")[2].GetAttribute("aria-pressed"));
        Assert.Contains("Sat", cut.Find(".wzdy-count-text").TextContent);

        Cell(cut, 0, 17).Click();                               // tapped again: off, and the pill goes out with it

        Assert.Equal("false", cut.FindAll(".wzdy-pill")[5].GetAttribute("aria-pressed"));
        Assert.DoesNotContain("Sat", cut.Find(".wzdy-count-text").TextContent);
    }

    [Fact]
    public void ATapOnADay_AddsOrTakesOffThatOneDay_AndTheCounterNamesTheDifference()
    {
        var cut = RenderPicking();
        cut.FindAll(".wzdy-pill")[2].Click();
        cut.FindAll(".wzdy-chip")[1].Click();

        Cell(cut, 0, 21).Click();                               // taken off
        Cell(cut, 0, 17).Click();                               // added (a Saturday)

        Assert.Equal("false", Cell(cut, 0, 21).GetAttribute("aria-pressed"));
        Assert.Equal("true", Cell(cut, 0, 17).GetAttribute("aria-pressed"));
        Assert.Equal("5", cut.Find(".wzdy-count-n").TextContent.Trim());
        Assert.Contains("21 Oct taken off", cut.Find(".wzdy-count-sub").TextContent);
        Assert.Contains("17 Oct added", cut.Find(".wzdy-count-sub").TextContent);
    }

    [Fact]
    public void TheFirstTapOnAnotherDay_MakesThatDayTheClass_NotASecondOne()
    {
        var cut = RenderPicking();

        Cell(cut, 0, 16).Click();

        Assert.Equal("false", Cell(cut, 0, 14).GetAttribute("aria-pressed"));
        Assert.Equal("true", Cell(cut, 0, 16).GetAttribute("aria-pressed"));
        Assert.Equal("1", cut.Find(".wzdy-count-n").TextContent.Trim());
        Assert.Equal(new DateOnly(2026, 10, 16), _picking.Date);
    }

    [Fact]
    public void WithEveryDayTakenOff_TheCounterIsReplacedByTheRefusalToLeave()
    {
        var cut = RenderPicking();

        Cell(cut, 0, 14).Click();

        Assert.Empty(cut.FindAll(".wzdy-count"));
        Assert.Equal("Pick at least one day.", cut.Find(".wzdy-err").TextContent.Trim());
        Assert.Equal("alert", cut.Find(".wzdy-err").GetAttribute("role"));
    }

    [Fact]
    public void TheDateChip_WaitsForATap_WhichIsTheLastDayAndNotAClass()
    {
        var cut = RenderPicking();
        cut.FindAll(".wzdy-pill")[2].Click();

        cut.FindAll(".wzdy-chip")[4].Click();
        Assert.Contains("tap the last day", cut.Find(".wzdy-hint[role=status]").TextContent);

        Cell(cut, 1, 4).Click();                                // Wed 4 Nov

        Assert.Equal(new DateOnly(2026, 11, 4), _picking.UntilDate);
        Assert.Equal("4", cut.Find(".wzdy-count-n").TextContent.Trim());   // 14, 21, 28 Oct and 4 Nov
        Assert.Contains("tap a day to add or take off", cut.Find(".wzdy-hint[role=status]").TextContent);
    }

    [Fact]
    public void TheStartAndTheLength_AreOneRowUnderTheCalendar()
    {
        var cut = RenderPicking();

        Assert.Equal("Start and length", cut.Find("#wzw-when-label").TextContent.Trim());
        var row = cut.Find(".wzw-startrow");
        Assert.NotNull(row.QuerySelector(".ftf"));
        Assert.NotNull(row.QuerySelector(".seg"));
    }

    [Fact]
    public void ThePickersChanges_ReachTheHost()
    {
        var cut = RenderPicking();

        cut.FindAll(".wzdy-pill")[0].Click();
        Cell(cut, 0, 20).Click();

        Assert.Equal(2, _changes);
    }
}

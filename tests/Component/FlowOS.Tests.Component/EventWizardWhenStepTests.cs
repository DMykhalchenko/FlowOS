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

    private EventWizardModel _model = EventWizardModel.CreateDefault(new DateTime(2026, 10, 14, 17, 25, 0));
    private int _changes;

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
    public void AnotherDate_OpensTheNativeDateInput_AndTakesItsValue()
    {
        var cut = RenderStep();
        Assert.Empty(cut.FindAll("input.wzw-date"));

        cut.Find(".wzw-day--other").Click();
        var input = cut.Find("input.wzw-date");
        Assert.Equal("date", input.GetAttribute("type"));
        Assert.Equal("2026-10-14", input.GetAttribute("min"));
        input.Change("2026-11-03");

        Assert.Equal(new DateOnly(2026, 11, 3), _model.Date);
        Assert.Equal("true", cut.Find(".wzw-day--other").GetAttribute("aria-checked"));
        Assert.All(cut.FindAll(".wzw-day:not(.wzw-day--other)"), d => Assert.Equal("false", d.GetAttribute("aria-checked")));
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
    public void TheRepeat_IsOnce_Weekly_Custom_AndOnlyCustomOpensTheSeriesChoices()
    {
        var cut = RenderStep();
        Assert.Equal(["Once", "Weekly", "Custom"], Items(cut, 1).Select(i => i.TextContent.Trim()).ToArray());
        Assert.Equal(2, cut.FindAll(".seg").Count);

        Items(cut, 1)[1].Click();
        Assert.Equal(EventRepeat.Weekly, _model.Repeat);
        Assert.Equal(2, cut.FindAll(".seg").Count);

        Items(cut, 1)[2].Click();
        Assert.Equal(EventRepeat.Custom, _model.Repeat);
        Assert.Equal(4, cut.FindAll(".seg").Count);
        Assert.Equal(["Week", "Month"], Items(cut, 2).Select(i => i.TextContent.Trim()).ToArray());
    }

    [Fact]
    public void ACustomSeries_TakesTheFrequency_TheEndMode_AndTheCountOrTheDate()
    {
        _model.Repeat = EventRepeat.Custom;
        var cut = RenderStep();

        Items(cut, 2)[1].Click();
        Assert.Equal(FlowOS.Modules.Scheduling.Domain.ValueObjects.RecurrenceFrequency.Monthly, _model.Frequency);

        cut.Find("input[type=number]").Change("12");
        Assert.Equal(12, _model.SeriesCount);

        Items(cut, 3)[1].Click();
        Assert.Equal(EventSeriesEnd.Until, _model.SeriesEnd);
        Assert.Empty(cut.FindAll("input[type=number]"));
        cut.FindAll("input.wzw-date").Last().Change("2027-01-15");
        Assert.Equal(new DateOnly(2027, 1, 15), _model.SeriesUntil);
    }

    [Fact]
    public void AnEmptyCount_IsWrittenAsNothing_NotAsZero()
    {
        _model.Repeat = EventRepeat.Custom;
        var cut = RenderStep();

        cut.Find("input[type=number]").Change("");

        Assert.Null(_model.SeriesCount);
    }

    [Fact]
    public void EachRefusal_SitsUnderItsOwnField()
    {
        _model.Repeat = EventRepeat.Custom;
        var cut = RenderStep(WhenError.StartInPast, WhenError.SeriesCountInvalid);

        var alerts = cut.FindAll(".wzw-err").Select(e => e.TextContent).ToArray();
        Assert.Equal(["The start has already passed. Pick a later time.", "Enter a number from 1 to 52."], alerts);
        Assert.All(cut.FindAll(".wzw-err"), e => Assert.Equal("alert", e.GetAttribute("role")));
    }

    [Fact]
    public void NoRefusal_NoMessage()
    {
        Assert.Empty(RenderStep().FindAll(".wzw-err"));
    }

    // #7431 S6b: the studio confirms ONE class, so a request offers no repeat.
    [Fact]
    public void ForARequest_NoRepeatIsOffered()
    {
        var model = EventWizardModel.CreateDefault(new DateTime(2026, 10, 14, 17, 25, 0));
        model.SetRequestedStudio(Guid.NewGuid(), "Студія");

        var cut = Render<EventWizardWhenStep>(p => p.Add(x => x.Model, model));

        Assert.DoesNotContain("Repeat", cut.Markup);
    }
}

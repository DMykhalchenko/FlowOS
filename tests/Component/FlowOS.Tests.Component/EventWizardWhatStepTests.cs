// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #7317 step 1 — the body of «Що за заняття»: the type segment, the single-part «Складники практики» discipline, the name,
// the collapsed optional description and «що взяти». It draws the model and writes the person's choices back into it; the
// rules are the model's (EventWizardModelTests).
public sealed class EventWizardWhatStepTests : FlowOSTestContext
{
    private readonly EventWizardModel _model = EventWizardModel.CreateDefault(new DateTime(2026, 10, 14, 17, 25, 0));
    private int _changes;

    // A small list → the OptionPicker renders inline chips (not a sheet), so a test can click one directly.
    private static readonly IReadOnlyList<PickerOption<string>> Disciplines =
        [new("hatha", "Хатха-йога"), new("vinyasa", "Віньяса")];

    private IRenderedComponent<EventWizardWhatStep> RenderStep(params WhatError[] errors) =>
        Render<EventWizardWhatStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Disciplines, Disciplines)
            .Add(x => x.Errors, errors)
            .Add(x => x.OnChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => _changes++)));

    // #7317 E3 — a class of a series cannot be retyped, so its type is a fact on the page and not a control.
    [Fact]
    public void ASeriesClass_ShowsItsTypeAsAFact_AndOffersNoChoice()
    {
        var series = EventWizardModel.FromSlot(
            new SlotEditDto(Guid.NewGuid(), "Хатха", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1), 10, Guid.NewGuid(), "hatha", null, "BookingOpen", EventType: "Series", InSeries: true, FollowingCount: 2),
            new DateTime(2027, 10, 30, 18, 0, 0), hallCapacity: null);

        var cut = Render<EventWizardWhatStep>(p => p
            .Add(x => x.Model, series)
            .Add(x => x.Disciplines, Disciplines)
            .Add(x => x.Errors, Array.Empty<WhatError>())
            .Add(x => x.OnChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => _changes++)));

        Assert.Equal("Series of classes", cut.Find(".wzt-fixed").TextContent.Trim());
        Assert.Empty(cut.FindAll(".seg .seg-item"));
    }

    // D52-R6 (board EventForm) — the schedule import has ONE entry: the line under the first step's fields of a NEW class.
    [Fact]
    public void ANewClass_OffersTheScheduleImport_BelowTheFields()
    {
        var cut = RenderStep();

        Assert.Equal("/admin/schedule/import", cut.Find("a.wzt-import").GetAttribute("href"));
    }

    // #11697 — a person with no studio is not offered the import (it needs a studio to read).
    [Fact]
    public void WhenTheHostTurnsTheImportOff_ANewClassOffersNone()
    {
        var cut = Render<EventWizardWhatStep>(p => p
            .Add(x => x.Model, EventWizardModel.CreateDefault(new DateTime(2027, 10, 30, 18, 0, 0)))
            .Add(x => x.Disciplines, Disciplines)
            .Add(x => x.Errors, Array.Empty<WhatError>())
            .Add(x => x.ImportOffered, false)
            .Add(x => x.OnChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => _changes++)));

        Assert.Empty(cut.FindAll("a.wzt-import"));
        Assert.NotEmpty(cut.FindAll("input[name=wzt-bring]"));      // the step itself is drawn: only the line is gone
    }

    [Fact]
    public void AnEditedClass_OffersNoScheduleImport()
    {
        var edited = EventWizardModel.FromSlot(
            new SlotEditDto(Guid.NewGuid(), "Хатха", new DateTimeOffset(2027, 11, 1, 17, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 11, 1, 18, 0, 0, TimeSpan.Zero), 10, Guid.NewGuid(), "hatha", null, "BookingOpen"),
            new DateTime(2027, 10, 30, 18, 0, 0), hallCapacity: null);

        var cut = Render<EventWizardWhatStep>(p => p
            .Add(x => x.Model, edited)
            .Add(x => x.Disciplines, Disciplines)
            .Add(x => x.Errors, Array.Empty<WhatError>())
            .Add(x => x.OnChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => _changes++)));

        Assert.Empty(cut.FindAll("a.wzt-import"));
    }

    [Fact]
    public void TheTypeOffersThreeChoices_WithClassSelectedByDefault()
    {
        var cut = RenderStep();

        var items = cut.FindAll(".seg .seg-item");
        Assert.Equal(3, items.Count);
        Assert.Equal("true", items[0].GetAttribute("aria-checked"));
    }

    // D52-K10d (boards EventForm / DeskWizard): the type is a choice ROW on a phone and the flat line choice from 1024 px — both are in the markup, the stylesheet draws one.
    [Fact]
    public void TheType_IsDrawnAsAChoiceRowAndAsALineChoice_BothAtTheCurrentType()
    {
        var cut = RenderStep();

        Assert.Equal(3, cut.FindAll(".wzt-type-line .seg-filled .seg-item").Count);
        var row = cut.Find("[data-testid=wizard-type-row]");
        Assert.Contains("Class", row.QuerySelector(".op-sheet-value")!.TextContent);
    }

    // The row writes the EventType it holds, as the segment does (and fixes the seats for «Індивідуальне»).
    [Theory]
    [InlineData(EventType.Masterclass)]
    [InlineData(EventType.Individual)]
    public async Task PickingTheTypeInTheRow_SetsTheModel_AndNotifies(EventType picked)
    {
        var cut = RenderStep();
        _changes = 0;

        await cut.InvokeAsync(() => cut.FindComponent<OptionPicker<string>>().Instance.ValueChanged.InvokeAsync(picked.ToString()));

        Assert.Equal(picked, _model.Type);
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void TypingAName_WritesItToTheModel_AndNotifies()
    {
        var cut = RenderStep();

        cut.FindAll("input.lf-input")[0].Change("Ранкова практика");

        Assert.Equal("Ранкова практика", _model.Title);
        Assert.True(_changes > 0);
    }

    [Fact]
    public void TheNameError_RendersOnlyWhenTheStepRefusesToLeave()
    {
        Assert.Empty(RenderStep().FindAll(".wzt-err"));
        Assert.Single(RenderStep(WhatError.TitleRequired).FindAll(".wzt-err"));
    }

    // #7669 (boards EventForm / EventFormPartsEmpty) — one row per part; with no discipline yet the row asks for one and no part can be added.
    [Fact]
    public void ANewClass_ShowsOnePartAskingForADiscipline_AndNoAddLink()
    {
        var cut = RenderStep();

        Assert.Contains("Choose a discipline", cut.Find("[data-testid=wizard-part]").TextContent);
        Assert.Empty(cut.FindAll(".wzt-add-part"));
    }

    [Fact]
    public void TwoParts_ShowTheirDisciplinesAndMinutes_WithTheTotal()
    {
        _model.Discipline = "hatha";
        _model.AddPart(new WizardPart("vinyasa", null, 45));

        var cut = RenderStep();

        var rows = cut.FindAll("[data-testid=wizard-part]");
        Assert.Equal(2, rows.Count);
        Assert.Single(cut.FindAll(".wzt-add-part"));   // the positive half of the absence above
        Assert.Contains("Віньяса", rows[1].TextContent);
        Assert.Contains("45 min", rows[1].TextContent);
        Assert.Contains($"{_model.DurationMinutes} min in total", cut.Markup);
    }

    // The discipline error is a publish-time refusal (never a leave-rule), so it renders only when the final pass supplies it.
    [Fact]
    public void TheDisciplineError_RendersWhenPublishRefusesIt()
    {
        Assert.Empty(RenderStep().FindAll(".wzt-err"));
        Assert.Single(RenderStep(WhatError.DisciplineRequired).FindAll(".wzt-err"));
    }

    [Fact]
    public void TheDescriptionIsCollapsed_UntilItIsOpened()
    {
        var cut = RenderStep();
        Assert.Empty(cut.FindAll("textarea.lfa-input"));

        cut.Find(".wzt-add").Click();
        Assert.Single(cut.FindAll("textarea.lfa-input"));
    }

    [Fact]
    public void ADescriptionAlreadyOnTheModel_OpensExpanded_WithNoAddAffordance()
    {
        _model.Description = "Два блоки з перервою.";

        var cut = RenderStep();

        Assert.Empty(cut.FindAll(".wzt-add"));
        Assert.Single(cut.FindAll("textarea.lfa-input"));
    }

    // Guards the display-order ↔ enum mapping: the segment writes the EventType it is LABELLED with, not its ordinal,
    // so a value inserted mid-enum later cannot silently mis-map (code review #7317).
    [Theory]
    [InlineData(0, EventType.Class)]
    [InlineData(1, EventType.Masterclass)]
    [InlineData(2, EventType.Individual)]
    public void PickingASegment_SetsTheTypeItIsLabelledWith(int index, EventType expected)
    {
        var cut = RenderStep();

        cut.FindAll(".seg .seg-item")[index].Click();

        Assert.Equal(expected, _model.Type);
    }

    // Owner Q5 / QA review: «Індивідуальне» is a one-on-one class, so choosing it fixes the seats at one at once.
    [Fact]
    public void ChoosingIndividual_FixesTheSeatsAtOne()
    {
        _model.Seats = 14; // carried from a hall default

        var cut = RenderStep();
        cut.FindAll(".seg .seg-item")[2].Click(); // «Індивідуальне»

        Assert.Equal(EventType.Individual, _model.Type);
        Assert.Equal(1, _model.Seats);
    }

    // Guards finding #2: once the description field is open (pre-filled or opened), clearing it must not snap it shut mid-edit.
    [Fact]
    public void ClearingAPreFilledDescription_LeavesTheFieldOpen()
    {
        _model.Description = "Два блоки з перервою.";
        var cut = RenderStep();

        cut.Find("textarea.lfa-input").Change(string.Empty);

        Assert.Equal(string.Empty, _model.Description);
        Assert.Single(cut.FindAll("textarea.lfa-input"));
        Assert.Empty(cut.FindAll(".wzt-add"));
    }
}

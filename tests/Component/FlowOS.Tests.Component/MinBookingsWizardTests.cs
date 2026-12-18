// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Domain = FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Tests.Component;

// D52-B1 (#10300) — «Скасувати, якщо мало записів» in the event wizard: the model's rule (1…seats, the hours list, off by default), the switch and rows of step 4
// (board EventPayTermsMinBookings) and the second line of «Місця й ціна» in «Перевірка» (board EventReviewMinBookings). The test context runs the default (English) resource.
public sealed class MinBookingsWizardTests : FlowOSTestContext
{
    private static readonly DateTime Now = new(2026, 10, 14, 17, 25, 0);

    private readonly EventWizardModel _model = EventWizardModel.CreateDefault(Now);
    private int _changes;

    public MinBookingsWizardTests()
    {
        _model.Seats = 8;
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingMinBookingsCancel));
    }

    private IRenderedComponent<EventWizardWhoStep> RenderStep(params WhoError[] errors) =>
        Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Errors, errors)
            .Add(x => x.OnChanged, EventCallback.Factory.Create(this, () => _changes++)));

    [Fact]
    public void TheRule_IsOffByDefault_AndSavesNothing()
    {
        Assert.False(_model.MinBookingsOn);
        Assert.Null(_model.MinBookingsForSave);
        Assert.Equal(3, _model.MinBookingsHours);
        Assert.DoesNotContain(WhoError.MinBookingsInvalid, _model.ValidateWho());
    }

    [Fact]
    public void TurningItOn_SavesTheMinimumAndTheHours()
    {
        _model.MinBookingsOn = true;
        _model.MinBookings = 3;
        _model.MinBookingsHours = 6;

        Assert.Equal(new Domain.MinBookingsRule(3, 6), _model.MinBookingsForSave);
    }

    [Fact]
    public void FewerSeats_PullTheMinimumDown_OnEveryPath()
    {
        _model.MinBookingsOn = true;
        _model.MinBookings = 6;

        _model.Seats = 4;

        Assert.Equal(4, _model.MinBookings);
        Assert.DoesNotContain(WhoError.MinBookingsInvalid, _model.ValidateWho());
    }

    [Fact]
    public void AMinimumAboveTheSeats_StopsTheStep()
    {
        _model.MinBookingsOn = true;
        _model.MinBookings = 9;

        Assert.Contains(WhoError.MinBookingsInvalid, _model.ValidateWho());
    }

    [Fact]
    public void AnHourOutsideTheList_StopsTheStep()
    {
        _model.MinBookingsOn = true;
        _model.MinBookingsHours = 5;

        Assert.Contains(WhoError.MinBookingsInvalid, _model.ValidateWho());
    }

    [Fact]
    public void AnEditedClass_StartsFromItsStoredRule_OrOff()
    {
        var start = new DateTimeOffset(2099, 1, 1, 18, 0, 0, TimeSpan.Zero);
        SlotEditDto Slot(int? count, int? hours) => new(
            Guid.NewGuid(), "Yoga", start, start.AddHours(1), 10, Guid.NewGuid(), "hatha", null, "BookingOpen",
            MinBookingsCount: count, MinBookingsHoursBefore: hours);

        var on = EventWizardModel.FromSlot(Slot(4, 12), start.UtcDateTime, 14);
        var off = EventWizardModel.FromSlot(Slot(null, null), start.UtcDateTime, 14);

        Assert.Equal(new Domain.MinBookingsRule(4, 12), on.MinBookingsForSave);
        Assert.Null(off.MinBookingsForSave);
    }

    private IReadOnlyList<string> ModeItems(IRenderedComponent<EventWizardWhoStep> cut) =>
        [.. cut.FindAll(".wzo-mb .seg")[0].QuerySelectorAll(".seg-item").Select(i => i.TextContent.Trim())];

    private static void ChooseMode(IRenderedComponent<EventWizardWhoStep> cut, string label) =>
        cut.FindAll(".wzo-mb .seg")[0].QuerySelectorAll(".seg-item").First(i => i.TextContent.Trim() == label).Click();

    [Fact]
    public void Step4_DrawsTheThreeChoices_NothingChosen_AndNoRows()
    {
        var cut = RenderStep();

        Assert.Equal(["Nothing", "Remind", "Cancel"], ModeItems(cut));
        Assert.Equal("Nothing", cut.Find(".wzo-mb .seg-on").TextContent.Trim());
        Assert.Empty(cut.FindAll(".wzo-mb .flow-stepper"));
        Assert.Single(cut.FindAll(".wzo-mb .seg"));
    }

    [Fact]
    public void WithTheFlagOff_TheRuleIsNotOffered()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OffReleaseFlagGate());

        var cut = RenderStep();

        Assert.Empty(cut.FindAll(".wzo-mb"));
    }

    [Fact]
    public void Cancel_TurnsTheRuleOn_AndDrawsTheMinimumAndTheHours()
    {
        var cut = RenderStep();

        ChooseMode(cut, "Cancel");

        Assert.True(_model.MinBookingsOn);
        Assert.Equal(LowAttendanceMode.Cancel, _model.LowAttendance);
        Assert.Equal(1, _changes);
        Assert.Single(cut.FindAll(".wzo-mb .flow-stepper"));
        Assert.Equal(9, cut.FindAll(".wzo-mb .seg-item").Count);
    }

    [Fact]
    public void Remind_DrawsTheMinimumOnly_AndNamesTheSpacesHours()
    {
        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.LowAttendanceHours, 12)
            .Add(x => x.OnChanged, EventCallback.Factory.Create(this, () => _changes++)));

        ChooseMode(cut, "Remind");

        Assert.Equal(LowAttendanceMode.Remind, _model.LowAttendance);
        Assert.False(_model.MinBookingsOn);
        Assert.Single(cut.FindAll(".wzo-mb .flow-stepper"));
        Assert.Equal(3, cut.FindAll(".wzo-mb .seg-item").Count);
        Assert.Contains("12", cut.Find(".wzo-mb-note").TextContent);
        Assert.Contains("remind", cut.Find(".wzo-mb-note").TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ForATeachersOwnClass_TheNoteNamesTheDefaultHours_NotTheStudiosThePageRead()
    {
        _model.SetOrganiser(EventOrganiser.Self);
        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.LowAttendanceHours, 12)
            .Add(x => x.OnChanged, EventCallback.Factory.Create(this, () => _changes++)));

        ChooseMode(cut, "Remind");

        Assert.True(_model.IsPersonal);
        Assert.Contains(" 6 ", cut.Find(".wzo-mb-note").TextContent);
        Assert.DoesNotContain("12", cut.Find(".wzo-mb-note").TextContent);
        Assert.Contains("we remind you", cut.Find(".wzo-mb-note").TextContent);
        Assert.DoesNotContain("hosts", cut.Find(".wzo-mb-note").TextContent);
        Assert.DoesNotContain("space’s settings", cut.Find(".wzo-mb-note").TextContent);
    }

    [Fact]
    public void ForAClassInARentedHall_TheNoteNamesTheHallsHours()
    {
        _model.SetOrganiser(EventOrganiser.Self);
        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.LowAttendanceHours, 3)
            .Add(x => x.RentedHallHours, 12)
            .Add(x => x.OnChanged, EventCallback.Factory.Create(this, () => _changes++)));

        ChooseMode(cut, "Remind");

        Assert.Contains(" 12 ", cut.Find(".wzo-mb-note").TextContent);
    }

    [Fact]
    public void TheReminder_SavesItsMinimum_AndNeverTheCancelRule()
    {
        _model.Seats = 10;
        _model.LowAttendance = LowAttendanceMode.Remind;
        _model.MinBookings = 4;

        Assert.Equal(4, _model.RemindBelowForSave);
        Assert.Null(_model.MinBookingsForSave);
        Assert.DoesNotContain(WhoError.MinBookingsInvalid, _model.ValidateWho());

        _model.MinBookings = 11;
        Assert.Contains(WhoError.MinBookingsInvalid, _model.ValidateWho());

        _model.LowAttendance = LowAttendanceMode.Cancel;
        _model.MinBookings = 4;
        Assert.Null(_model.RemindBelowForSave);
        Assert.Equal(new Domain.MinBookingsRule(4, 3), _model.MinBookingsForSave);

        _model.LowAttendance = LowAttendanceMode.Nothing;
        Assert.Null(_model.RemindBelowForSave);
        Assert.Null(_model.MinBookingsForSave);
    }

    [Fact]
    public void AnEditedClass_KeepsItsReminder_WhenOnlyTheTitleChanges()
    {
        var start = new DateTimeOffset(2099, 1, 1, 18, 0, 0, TimeSpan.Zero);
        var slot = new SlotEditDto(Guid.NewGuid(), "Yoga", start, start.AddHours(1), 10, Guid.NewGuid(), "hatha", null, "BookingOpen", RemindBelowCount: 3);

        var model = EventWizardModel.FromSlot(slot, start.UtcDateTime, 14);
        model.Title = "Yoga, renamed";

        Assert.Equal(LowAttendanceMode.Remind, model.LowAttendance);
        Assert.Equal(3, model.RemindBelowForSave);
        Assert.Null(model.MinBookingsForSave);
    }

    [Fact]
    public void ANewClass_OpensWithTheSpacesReminder_ClampedToItsSeats()
    {
        var model = EventWizardModel.CreateDefault(new DateTime(2026, 11, 13, 12, 0, 0));
        model.Seats = 2;

        model.ApplyRemindDefault(5);

        Assert.Equal(LowAttendanceMode.Remind, model.LowAttendance);
        Assert.Equal(2, model.MinBookings);
        model.Seats = 20;
        Assert.Equal(5, model.MinBookings);
    }

    [Fact]
    public void TheStepper_RunsFromOneToTheSeats()
    {
        _model.MinBookingsOn = true;
        _model.Seats = 2;
        var cut = RenderStep();
        var keys = cut.FindAll(".wzo-mb .flow-stepper__key");

        keys[1].Click();
        Assert.Equal(2, _model.MinBookings);
        cut.FindAll(".wzo-mb .flow-stepper__key")[1].Click();
        Assert.Equal(2, _model.MinBookings);

        cut.FindAll(".wzo-mb .flow-stepper__key")[0].Click();
        cut.FindAll(".wzo-mb .flow-stepper__key")[0].Click();
        Assert.Equal(1, _model.MinBookings);
    }

    [Fact]
    public void PickingAnHour_WritesItToTheModel()
    {
        _model.MinBookingsOn = true;
        var cut = RenderStep();

        cut.FindAll(".wzo-mb .seg-item")[3 + 4].Click();   // Nothing · Remind · Cancel, then 1 · 2 · 3 · 6 · 12 · 24 → 12

        Assert.Equal(12, _model.MinBookingsHours);
    }

    [Fact]
    public void TheNote_SaysWhatWillHappen_WithTheChosenNumbers()
    {
        _model.MinBookingsOn = true;
        _model.MinBookings = 3;
        _model.MinBookingsHours = 6;

        var note = RenderStep().Find(".wzo-mb-note").TextContent;

        Assert.Contains("fewer than 3 people have booked 6 hours before the start", note);
    }

    [Fact]
    public void AnInvalidMinimum_ShowsItsError()
    {
        _model.MinBookingsOn = true;

        var cut = RenderStep(WhoError.MinBookingsInvalid);

        Assert.Contains("from 1 to 8", cut.Find(".wzo-err").TextContent);
    }

    private IRenderedComponent<EventWizardReviewStep> RenderReview() =>
        Render<EventWizardReviewStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.OnEdit, EventCallback.Factory.Create<int>(this, _ => { })));

    [Fact]
    public void Review_HasNoRuleLine_WhileNothingIsChosen()
    {
        Assert.Empty(RenderReview().FindAll(".wzr-sub"));
    }

    [Fact]
    public void Review_NamesTheRule_UnderTheSeatsAndPrice()
    {
        _model.MinBookingsOn = true;
        _model.MinBookings = 3;
        _model.MinBookingsHours = 3;

        var line = Assert.Single(RenderReview().FindAll(".wzr-sub"));

        Assert.Equal("Cancelled if fewer than 3 bookings 3 h before the start", line.TextContent);
    }

    [Fact]
    public void Review_NamesTheReminder_WithTheSpacesHours()
    {
        _model.LowAttendance = LowAttendanceMode.Remind;
        _model.MinBookings = 3;

        var cut = Render<EventWizardReviewStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.LowAttendanceHours, 6)
            .Add(x => x.OnEdit, EventCallback.Factory.Create<int>(this, _ => { })));
        var line = Assert.Single(cut.FindAll(".wzr-sub"));

        Assert.Equal("We remind you if fewer than 3 are booked 6 h before the start", line.TextContent);
    }

    [Fact]
    public void Review_SaysNoBookings_ForAMinimumOfOne()
    {
        _model.MinBookingsOn = true;
        _model.MinBookings = 1;
        _model.MinBookingsHours = 24;

        var line = Assert.Single(RenderReview().FindAll(".wzr-sub"));

        Assert.Equal("Cancelled if there are no bookings 24 h before the start", line.TextContent);
    }
}

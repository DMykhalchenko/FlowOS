// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7317 step 4 — the body of «Хто й скільки» (slice S4a): the seats stepper and the price. It draws the model and writes
// the person's choices back into it; the rules — including the hall's seat ceiling, which travels on the model — are the
// model's (EventWizardModelTests).
public sealed class EventWizardWhoStepTests : FlowOSTestContext
{
    private readonly EventWizardModel _model = EventWizardModel.CreateDefault(new DateTime(2026, 10, 14, 17, 25, 0));
    private int _changes;

    private static readonly IReadOnlyList<StudioInstructorDto> OneTeacher = [new(Guid.NewGuid(), "Марія Бондар", null)];

    private IRenderedComponent<EventWizardWhoStep> RenderStep(bool withHall = false, params WhoError[] errors)
    {
        if (withHall)
        {
            _model.HallId = Guid.NewGuid();
            _model.HallCapacity = 14;
        }

        return Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Errors, errors)
            .Add(x => x.OnChanged, EventCallback.Factory.Create(this, () => _changes++)));
    }

    [Fact]
    public void TheTeacherPicker_IsShown_AndItsErrorRendersWhenRefused()
    {
        Assert.Single(RenderStep().FindAll(".wzr-row"));   // «Веде» is a pick row (board EventTeach)
        Assert.Single(RenderStep(false, WhoError.TeacherRequired).FindAll(".wzo-err"));
    }

    [Fact]
    public void PickingATeacher_WritesTheInstructorToTheModel()
    {
        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Instructors, OneTeacher)
            .Add(x => x.OnChanged, EventCallback.Factory.Create(this, () => _changes++)));

        cut.Find(".wzr-row").Click();       // the row opens the sheet «Хто веде»
        cut.Find(".wzc-item").Click();      // a tap marks a leader; nothing changes yet
        Assert.Null(_model.InstructorId);

        ChooseOnTheDock(cut);               // «Обрати» (board EventTeach)

        Assert.Equal(OneTeacher[0].Id, _model.InstructorId);
    }

    // Code review #7317 S4b: an empty roster is not a dead end — the required «Веде» offers a way to add one. Since #7431 S4 it is the sheet's «+ Додати інструктора».
    [Fact]
    public void AnEmptyRoster_StillOffersToAddAnInstructor_InTheSheet()
    {
        var added = 0;
        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.OnAddInstructor, EventCallback.Factory.Create(this, () => added++)));

        cut.Find(".wzr-row").Click();
        cut.Find(".wzc-add").Click();

        Assert.Equal(1, added);
    }

    // D21-N1/N2: an account makes a «викладач» with an avatar, no account an «інструктор» with a dashed circle; the role stands on the right and the words never mix.
    [Fact]
    public void TheSheet_NamesEachLeaderByRole_AndDrawsADashedCircleOnlyForAnInstructor()
    {
        var teacher = new StudioInstructorDto(Guid.NewGuid(), "Марія Коваленко", Guid.NewGuid());
        var instructor = new StudioInstructorDto(Guid.NewGuid(), "Петро Іваненко", null);
        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Instructors, [teacher, instructor]));

        cut.Find(".wzr-row").Click();
        var items = cut.FindAll(".wzc-item");

        Assert.Equal(2, items.Count);
        Assert.Contains("teacher", items[0].TextContent);       // roles are lower case on the board
        Assert.Contains("instructor", items[1].TextContent);
        Assert.Empty(items[0].QuerySelectorAll(".wza--dashed"));
        Assert.Single(items[0].QuerySelectorAll(".wza--person"));
        Assert.Single(items[1].QuerySelectorAll(".wza--dashed"));
    }

    [Fact]
    public void TheRow_ShowsTheChosenLeaderWithTheirRole_AndAPlaceholderBeforeAnyChoice()
    {
        var before = Render<EventWizardWhoStep>(p => p.Add(x => x.Model, _model).Add(x => x.Instructors, OneTeacher));
        Assert.Contains("Choose who leads", before.Find(".wzr-row").TextContent);

        _model.InstructorId = OneTeacher[0].Id;
        var after = Render<EventWizardWhoStep>(p => p.Add(x => x.Model, _model).Add(x => x.Instructors, OneTeacher));
        Assert.Contains(OneTeacher[0].DisplayName, after.Find(".wzr-row").TextContent);
    }

    [Fact]
    public void TheStepper_Increments_AndWillNotGoBelowOne()
    {
        _model.Seats = 1;
        var cut = RenderStep();

        var buttons = cut.FindAll(".wzo-stepper-btn");
        Assert.True(buttons[0].HasAttribute("disabled")); // «−» off at one seat

        buttons[1].Click(); // «+»
        Assert.Equal(2, _model.Seats);
        Assert.True(_changes > 0);
    }

    [Fact]
    public void WithAHall_TheStepperCapsAtItsCapacity()
    {
        _model.Seats = 14;
        var cut = RenderStep(withHall: true);

        Assert.True(cut.FindAll(".wzo-stepper-btn")[1].HasAttribute("disabled")); // «+» off at the hall's 14
    }

    // Owner Q5 / QA review: «Індивідуальне» is one seat, and step 4 hides the «Місць» stepper for it.
    [Fact]
    public void Individual_HidesTheSeatsStepper_ButKeepsThePrice()
    {
        _model.Type = EventType.Individual;

        var cut = RenderStep();

        Assert.Empty(cut.FindAll(".wzo-stepper"));
        Assert.Single(cut.FindAll("input[name=wzo-price]"));
    }

    [Fact]
    public void TypingAPrice_WritesItToTheModel()
    {
        var cut = RenderStep();

        cut.Find("input[name=wzo-price]").Change("150");

        Assert.Equal(150m, _model.Price);
    }

    [Fact]
    public void TheErrors_RenderWhenRefused()
    {
        var cut = RenderStep(withHall: false, WhoError.SeatsInvalid, WhoError.PriceNegative);

        Assert.Equal(2, cut.FindAll(".wzo-err").Count);
    }

    // «Перше заняття безкоштовне» is a studio policy shown as a FACT line, not a switch (owner 2026-10-20). Drawn only while the policy is on AND the class has a
    // price (a trial is a discount on a priced class, #5010). The positive case is in the same test as the absences, so a missing selector cannot pass them.
    [Theory]
    [InlineData(true, 350, true)]    // policy on, priced → the line
    [InlineData(true, 0, false)]     // policy on, free class → nothing to discount
    [InlineData(false, 350, false)]  // no policy → no line
    public void TheTrialFact_IsShownOnlyForAPricedClass_UnderAnActivePolicy(bool policy, int price, bool expected)
    {
        _model.Price = price;

        var cut = Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Instructors, OneTeacher)
            .Add(x => x.StudioTrialPolicy, policy));

        Assert.Equal(expected, cut.FindAll(".wzo-fact").Count == 1);
        if (expected)
        {
            Assert.Contains("First class free", cut.Find(".wzo-fact").TextContent);
            Assert.Empty(cut.FindAll("[role=switch]"));   // a fact, never a switch
        }
    }

    // The sheet's dock is «Назад · Обрати»: the last key is the primary one, and only it changes anything.
    private void ChooseOnTheDock(IRenderedComponent<EventWizardWhoStep> cut)
    {
        var key = Services.GetRequiredService<ShellDockState>().Current!.Keys!.Last();
        Assert.Equal("Choose", key.Label);
        cut.InvokeAsync(() => key.OnClick.InvokeAsync());
    }
}

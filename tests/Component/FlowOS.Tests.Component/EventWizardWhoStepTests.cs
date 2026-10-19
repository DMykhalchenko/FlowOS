// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #7317 step 4 — the body of «Хто й скільки» (slice S4a): the seats stepper and the price. It draws the model and writes
// the person's choices back into it; the rules are the model's (EventWizardModelTests).
public sealed class EventWizardWhoStepTests : FlowOSTestContext
{
    private readonly EventWizardModel _model = EventWizardModel.CreateDefault(new DateTime(2026, 10, 14, 17, 25, 0));
    private int _changes;

    private static readonly IReadOnlyList<HallDto> Hall14 = [new(Guid.NewGuid(), "Світлий зал", 14, null, null, [])];

    private IRenderedComponent<EventWizardWhoStep> RenderStep(bool withHall = false, params WhoError[] errors)
    {
        if (withHall)
            _model.HallId = Hall14[0].Id;

        return Render<EventWizardWhoStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Halls, withHall ? Hall14 : [])
            .Add(x => x.Errors, errors)
            .Add(x => x.OnChanged, EventCallback.Factory.Create(this, () => _changes++)));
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

    [Fact]
    public void AHallSmallerThanTheSeats_TrimsThemToItsCeiling()
    {
        _model.Seats = 30; // carried over from a bigger room

        RenderStep(withHall: true); // the hall seats 14

        Assert.Equal(14, _model.Seats);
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
}

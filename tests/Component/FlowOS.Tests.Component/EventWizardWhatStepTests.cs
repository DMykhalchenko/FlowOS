// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #7317 step 1 — the body of «Що за заняття»: the type segment, the name, the collapsed optional description and «що взяти».
// It draws the model and writes the person's choices back into it; the rules are the model's (EventWizardModelTests).
public sealed class EventWizardWhatStepTests : FlowOSTestContext
{
    private readonly EventWizardModel _model = EventWizardModel.CreateDefault(new DateTime(2026, 10, 14, 17, 25, 0));
    private int _changes;

    private IRenderedComponent<EventWizardWhatStep> RenderStep(params WhatError[] errors) =>
        Render<EventWizardWhatStep>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Errors, errors)
            .Add(x => x.OnChanged, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => _changes++)));

    [Fact]
    public void TheTypeOffersThreeChoices_WithClassSelectedByDefault()
    {
        var cut = RenderStep();

        var items = cut.FindAll(".seg .seg-item");
        Assert.Equal(3, items.Count);
        Assert.Equal("true", items[0].GetAttribute("aria-checked"));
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
}

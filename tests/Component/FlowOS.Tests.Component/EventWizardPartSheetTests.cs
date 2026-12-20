// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #7669 (boards EventFormPartSheet / EventFormPartDiscipline) — the sheet of one part of a class and the model behind it.
public sealed class EventWizardPartSheetTests : FlowOSTestContext
{
    private static readonly IReadOnlyList<PickerOption<string>> Disciplines =
        [new("hatha", "Хатха-йога"), new("vinyasa", "Віньяса"), new("breath", "Дихання"), new("sound", "Звук")];

    private readonly EventWizardModel _model = EventWizardModel.CreateDefault(new DateTime(2027, 10, 14, 17, 25, 0));
    private readonly List<string> _added = [];

    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    private IRenderedComponent<EventWizardPartSheet> RenderSheet(int? index, LeaderDisciplineList? list = null) =>
        Render<EventWizardPartSheet>(p => p
            .Add(x => x.Model, _model)
            .Add(x => x.Index, index)
            .Add(x => x.Disciplines, Disciplines)
            .Add(x => x.LeaderDisciplines, _ => Task.FromResult(list ?? LeaderDisciplineList.Unknown))
            .Add(x => x.AddDiscipline, option =>
            {
                _added.Add(option.Value);
                return Task.FromResult(true);
            }));

    private static string[] Pills(IRenderedComponent<EventWizardPartSheet> cut) => [.. cut.FindAll(".wzp-pill").Select(p => p.TextContent.Trim())];

    [Fact]
    public void TheLeadersOwnList_IsOfferedAsPills()
    {
        var cut = RenderSheet(0, new LeaderDisciplineList(["hatha", "breath"], CanAdd: false));

        Assert.Equal(["Хатха-йога", "Дихання"], Pills(cut));
        Assert.Empty(cut.FindAll(".wzp-other"));
    }

    [Fact]
    public async Task ANewPart_IsAddedWithTheChosenDiscipline()
    {
        _model.Discipline = "hatha";
        var cut = RenderSheet(null, new LeaderDisciplineList(["hatha", "breath"], CanAdd: false));

        await cut.InvokeAsync(() => cut.FindAll(".wzp-pill")[1].Click());
        await cut.InvokeAsync(() => Dock.Current!.Keys!.Last().OnClick.InvokeAsync());

        Assert.Equal(["hatha", "breath"], _model.Parts.Select(p => p.Discipline));
        Assert.Equal(EventWizardModel.DefaultPartMinutes, _model.Parts[1].Minutes);
    }

    [Fact]
    public void WithTwoDisciplinesTaken_TheOthersAreOff_AndTheSheetSaysWhy()
    {
        _model.Discipline = "hatha";
        _model.AddPart(new WizardPart("breath", null, 30));

        var cut = RenderSheet(null, new LeaderDisciplineList(["hatha", "vinyasa", "breath"], CanAdd: true));

        Assert.Equal([false, true, false], cut.FindAll(".wzp-pill").Select(p => p.HasAttribute("disabled")));
        Assert.Contains("Хатха-йога and Дихання", cut.Find(".wzp-hint").TextContent);
    }

    [Fact]
    public async Task OtherDiscipline_IsAddedToTheProfile_AndChosen()
    {
        var cut = RenderSheet(0, new LeaderDisciplineList(["hatha"], CanAdd: true));

        await cut.InvokeAsync(() => cut.FindComponent<OptionPicker<string>>().Instance.ValueChanged.InvokeAsync("sound"));

        Assert.Equal(["sound"], _added);
        Assert.Equal(["Хатха-йога", "Звук"], Pills(cut));
        Assert.Equal("true", cut.FindAll(".wzp-pill")[1].GetAttribute("aria-checked"));
    }

    [Fact]
    public async Task RemovingTheFirstPart_PromotesTheSecond()
    {
        _model.Discipline = "hatha";
        _model.AddPart(new WizardPart("breath", null, 30));
        var cut = RenderSheet(0);

        await cut.InvokeAsync(() => cut.Find(".wzp-remove").Click());

        Assert.Equal("breath", _model.Discipline);
        Assert.Single(_model.Parts);
    }

    [Fact]
    public void WithParts_TheDurationIsTheirSum_AndTheyAreSaved()
    {
        _model.Discipline = "hatha";
        var whole = _model.DurationMinutes;
        _model.AddPart(new WizardPart("breath", null, 20));

        Assert.Equal(whole + 20, _model.DurationMinutes);
        Assert.Equal(["hatha", "breath"], _model.PartsToSave!.Select(p => p.Discipline));
    }

    [Fact]
    public void AClassWithOnePart_SavesNone()
    {
        _model.Discipline = "hatha";

        Assert.Null(_model.PartsToSave);
    }
}

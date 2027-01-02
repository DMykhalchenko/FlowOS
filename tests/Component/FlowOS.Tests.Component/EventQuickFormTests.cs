// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #14115 (board EventQuick) — a teacher with no studio creates a class on one screen, over the same model as the five steps.
public sealed class EventQuickFormTests : FlowOSTestContext
{
    private static readonly IReadOnlyList<PickerOption<string>> Disciplines = [new("Yoga", "Yoga"), new("Guitar", "Guitar")];

    private EventWizardModel? _published;
    private EventWizardModel? _drafted;

    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    private IRenderedComponent<EventWizardHost> RenderHost(bool noStudio = true, LeaderDisciplineList? own = null, EventWizardModel? prefill = null, bool isPrefill = false, Func<PickerOption<string>, Task<bool>>? add = null) =>
        Render<EventWizardHost>(p => p
            .Add(x => x.NoStudio, noStudio)
            .Add(x => x.Disciplines, Disciplines)
            .Add(x => x.LeaderDisciplines, (Guid? _) => Task.FromResult(own ?? LeaderDisciplineList.Unknown))
            .Add(x => x.AddDiscipline, add)
            .Add(x => x.Resume, prefill)
            .Add(x => x.ResumeIsPrefill, isPrefill)
            .Add(x => x.OnSaveDraft, EventCallback.Factory.Create<EventWizardModel>(this, m => _drafted = m))
            .Add(x => x.OnPublish, EventCallback.Factory.Create<EventWizardModel>(this, m => _published = m)));

    private Task PressAsync(IRenderedComponent<EventWizardHost> cut, string label) =>
        cut.InvokeAsync(() => Dock.Current!.Keys!.Single(k => k.Label == label).OnClick.InvokeAsync());

    private static EventWizardModel ModelOf(IRenderedComponent<EventWizardHost> cut) => cut.FindComponent<EventWizardPreview>().Instance.Model;

    private static void Fill(IRenderedComponent<EventWizardHost> cut)
    {
        cut.Find("input[name=eqf-title]").Change("Guitar for beginners");
        cut.Find("input[name=eqf-address]").Change("The park, by the fountain");
        cut.Find("input[name=eqf-price]").Change("350");
        // Tomorrow is always ahead, whatever the hour the suite runs at.
        var model = ModelOf(cut);
        model.ResetDays();
        model.MoveToDate(model.Date.AddDays(7));
    }

    [Fact]
    public void WithNoStudio_TheOneScreenOpens_AndAStudioKeepsTheFiveSteps()
    {
        Assert.Single(RenderHost().FindAll(".eqf"));
        var studio = RenderHost(noStudio: false);
        Assert.Empty(studio.FindAll(".eqf"));
        Assert.Equal(5, studio.FindAll(".wiz-seg").Count);
    }

    [Fact]
    public async Task Create_HandsOverTheWizardsOwnDefaults_ForWhatTheScreenDoesNotAsk()
    {
        var cut = RenderHost(own: new LeaderDisciplineList(["Guitar"], true));
        var defaults = EventWizardModel.CreateDefault(ModelOf(cut).StartLocal);
        Fill(cut);

        await PressAsync(cut, "Create");

        var made = Assert.IsType<EventWizardModel>(_published);
        Assert.Equal(("Guitar for beginners", "Guitar", "The park, by the fountain", 350m), (made.Title, made.Discipline, made.Address, made.Price));
        Assert.True(made.IsSelf);
        Assert.Equal(EventPlace.Elsewhere, made.Place);
        Assert.Equal((defaults.Type, defaults.DurationMinutes, 10, defaults.PayTiming), (made.Type, made.DurationMinutes, made.Seats, made.PayTiming));
    }

    [Fact]
    public async Task ARefusedCreate_NamesEveryFieldAtFault_AndStaysOnTheScreen()
    {
        var cut = RenderHost();

        await PressAsync(cut, "Create");

        Assert.Null(_published);
        Assert.Single(cut.FindAll(".eqf"));
        Assert.Contains("discipline", cut.Find(".eqf-err").TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("true", cut.Find("input[name=eqf-title]").GetAttribute("aria-invalid"));
        Assert.Equal("true", cut.Find("input[name=eqf-address]").GetAttribute("aria-invalid"));
    }

    // The errors are the form's parameters: a focus asked for before they are drawn finds none and goes nowhere (seen live, 2027-01-02).
    [Fact]
    public async Task ARefusedCreate_MovesTheFocusToTheFirstFieldAtFault()
    {
        var cut = RenderHost(own: new LeaderDisciplineList(["Guitar"], true));
        cut.Find("input[name=eqf-title]").Change("Guitar");

        var address = cut.Find("input[name=eqf-address]").GetAttribute("blazor:elementReference");
        Assert.False(string.IsNullOrEmpty(address));

        await PressAsync(cut, "Create");

        var focused = JSInterop.VerifyFocusAsyncInvoke();
        Assert.Equal(address, ((ElementReference)focused.Arguments[0]!).Id);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("")]
    public async Task ATypedSeatCountThatIsNotACount_IsRefusedUnderTheField(string typed)
    {
        var cut = RenderHost(own: new LeaderDisciplineList(["Guitar"], true));
        Fill(cut);

        cut.Find("input[name=eqf-seats]").Change(typed);

        Assert.Equal("true", cut.Find("input[name=eqf-seats]").GetAttribute("aria-invalid"));
        await PressAsync(cut, "Create");
        Assert.Null(_published);

        cut.Find("input[name=eqf-seats]").Change("30");
        await PressAsync(cut, "Create");
        Assert.Equal(30, _published!.Seats);
    }

    [Fact]
    public async Task AllSettings_CarriesWhatWasTyped_ThereAndBack()
    {
        var cut = RenderHost();
        cut.Find("input[name=eqf-title]").Change("Guitar");
        cut.Find("input[name=eqf-seats]").Change("25");

        cut.Find(".eqf-all").Click();
        Assert.Empty(cut.FindAll(".eqf"));
        Assert.Equal("Guitar", cut.FindAll("input.lf-input")[0].GetAttribute("value"));
        cut.FindAll("input.lf-input")[0].Change("Guitar for two");

        await PressAsync(cut, "Back");
        Assert.Equal("Guitar for two", cut.Find("input[name=eqf-title]").GetAttribute("value"));
        Assert.Equal("25", cut.Find("input[name=eqf-seats]").GetAttribute("value"));
    }

    // What the one screen cannot draw is never hidden behind it: the first step then leaves the form, as it always did.
    [Fact]
    public async Task AClassTheScreenCannotShow_KeepsTheSteps()
    {
        var cut = RenderHost();
        cut.Find(".eqf-all").Click();
        await cut.InvokeAsync(() => ModelOf(cut).SetFormat(EventFormat.Hybrid));
        cut.FindAll("input.lf-input")[0].Change("Guitar");

        Assert.Contains(Dock.Current!.Keys!, k => k.Label == "Cancel");
        Assert.DoesNotContain(Dock.Current!.Keys!, k => k.Label == "Back");
    }

    [Fact]
    public void ThePersonsOwnDiscipline_IsPrefilled_AndAPrefilledOneStays()
    {
        Assert.Equal("Guitar", ModelOf(RenderHost(own: new LeaderDisciplineList(["Guitar"], true))).Discipline);

        var prefill = EventWizardModel.CreateDefault(new DateTime(2099, 1, 4, 10, 0, 0));
        prefill.Discipline = "Yoga";
        prefill.SetOrganiser(EventOrganiser.Self);
        var cut = RenderHost(own: new LeaderDisciplineList(["Guitar"], true), prefill: prefill, isPrefill: true);
        Assert.Single(cut.FindAll(".eqf"));
        Assert.Equal("Yoga", ModelOf(cut).Discipline);
    }

    [Fact]
    public void AReopenedDraft_IsNotAPrefill_AndOpensTheSteps()
    {
        var draft = EventWizardModel.CreateDefault(new DateTime(2099, 1, 4, 10, 0, 0));
        draft.SetOrganiser(EventOrganiser.Self);
        draft.SetPlace(EventPlace.Elsewhere);

        Assert.Empty(RenderHost(prefill: draft).FindAll(".eqf"));
    }

    [Fact]
    public async Task ADraft_NeedsANameOnly()
    {
        var cut = RenderHost();
        await PressAsync(cut, "Draft");
        Assert.Null(_drafted);
        Assert.Equal("true", cut.Find("input[name=eqf-title]").GetAttribute("aria-invalid"));

        cut.Find("input[name=eqf-title]").Change("Guitar");
        await PressAsync(cut, "Draft");
        Assert.Equal("Guitar", _drafted!.Title);
    }

    [Fact]
    public void OnlineAsksForALink_InPlaceOfTheAddress()
    {
        var cut = RenderHost();

        cut.FindAll(".eqf button").Single(b => b.TextContent.Trim() == "Online").Click();

        Assert.True(ModelOf(cut).IsOnline);
        Assert.Empty(cut.FindAll("input[name=eqf-address]"));
        Assert.Single(cut.FindComponents<EventWizardLinkWays>());
    }
}

// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7317 — the host of the five-step wizard (dark behind Release.Scheduling.EventWizard): which step the person is on, and where «Скасувати» goes.
// The rows of each step arrive in later slices, so these tests pin the navigation and the dock, which is all the host does today.
public sealed class EventWizardHostTests : FlowOSTestContext
{
    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    private string[] KeyLabels() => Dock.Current!.Keys!.Select(k => k.Label).ToArray();

    private Task PressAsync(IRenderedComponent<EventWizardHost> cut, int key) =>
        cut.InvokeAsync(() => Dock.Current!.Keys![key].OnClick.InvokeAsync());

    // Step 1 refuses to be left without a name (#7317 slice S1); every test that moves past it first gives the class one.
    // The title is the first line-field of step 1 (the second is the optional «що взяти»).
    private Task NameItAsync(IRenderedComponent<EventWizardHost> cut) =>
        cut.InvokeAsync(() => cut.FindAll("input.lf-input")[0].Change("Практика"));

    // Step 3 «У просторі» needs a hall (#7317 slice S3b); passing one lets the host preselect it so a test can move past step 3.
    private static readonly IReadOnlyList<HallDto> OneHall = [new(Guid.NewGuid(), "Світлий зал", 14, null, null, [])];

    // Step 4 «Веде» needs a teacher (#7317 slice S4b); unlike the hall it is not preselected, so a test picks one from the list.
    private static readonly IReadOnlyList<StudioInstructorDto> OneTeacher = [new(Guid.NewGuid(), "Марія Бондар", null)];

    private Task PickTeacherAsync(IRenderedComponent<EventWizardHost> cut) =>
        cut.InvokeAsync(() => cut.FindAll(".wzo-teacher .fep-result-btn")[0].Click());

    [Fact]
    public void Opens_OnStepOne_WithTheFiveTitles_AndTheCreateDock()
    {
        var cut = Render<EventWizardHost>();

        Assert.Equal("New class · step 1 of 5", cut.Find(".wiz-eyebrow").TextContent);
        Assert.Equal("What kind of class", cut.Find("h1").TextContent);
        Assert.Equal(5, cut.FindAll(".wiz-seg").Count);
        Assert.Equal(["Cancel", "Draft", "Next"], KeyLabels());
    }

    [Fact]
    public async Task Next_GoesForward_AndBack_GoesBack()
    {
        var cut = Render<EventWizardHost>();
        await NameItAsync(cut);

        await PressAsync(cut, 2);
        Assert.Equal("When", cut.Find("h1").TextContent);
        Assert.Equal(["Back", "Draft", "Next"], KeyLabels());

        await PressAsync(cut, 0);
        Assert.Equal("What kind of class", cut.Find("h1").TextContent);
    }

    [Fact]
    public async Task OnTheLastStep_TheDockOffersTheFinishKey_AndNextCannotGoPastIt()
    {
        var cut = Render<EventWizardHost>(p => p.Add(x => x.Halls, OneHall).Add(x => x.Instructors, OneTeacher));
        await NameItAsync(cut);
        await PressAsync(cut, 2); // → 2
        await PressAsync(cut, 2); // → 3
        await PressAsync(cut, 2); // → 4
        await PickTeacherAsync(cut); // «Веде» is required to leave step 4
        await PressAsync(cut, 2); // → 5

        Assert.Equal("Review", cut.Find("h1").TextContent);
        Assert.Equal(["Back", "Draft", "Create class"], KeyLabels());
        Assert.Equal("step", cut.FindAll(".wiz-seg")[4].GetAttribute("aria-current"));
    }

    [Fact]
    public async Task ATapOnASegment_JumpsToThatStep()
    {
        var cut = Render<EventWizardHost>(p => p.Add(x => x.Halls, OneHall));
        await NameItAsync(cut);

        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[3].Click());

        Assert.Equal("Who and how many", cut.Find("h1").TextContent);
    }

    private static string DateIn(int days) => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(days).ToString("yyyy-MM-dd");

    private async Task SetOtherDateAsync(IRenderedComponent<EventWizardHost> cut, string date)
    {
        await cut.InvokeAsync(() => cut.Find(".wzw-day--other").Click());
        await cut.InvokeAsync(() => cut.Find("input.wzw-date").Change(date));
    }

    [Fact]
    public async Task StepTwo_ShowsItsBody_AndTheDefaultIsAStartThatMayBeLeft()
    {
        var cut = Render<EventWizardHost>();
        await NameItAsync(cut);

        await PressAsync(cut, 2);

        Assert.Equal(7, cut.FindAll(".wzw-day:not(.wzw-day--other)").Count);
        Assert.Empty(cut.FindAll(".wzw-err"));
        await PressAsync(cut, 2);
        Assert.Equal("Where", cut.Find("h1").TextContent);
    }

    [Fact]
    public async Task AStartInThePast_StopsNext_ShowsWhy_AndFixingItClearsTheMessageAndLetsTheStepGo()
    {
        var cut = Render<EventWizardHost>();
        await NameItAsync(cut);
        await PressAsync(cut, 2);
        await SetOtherDateAsync(cut, DateIn(-21));

        await PressAsync(cut, 2);

        Assert.Equal("When", cut.Find("h1").TextContent);
        Assert.Single(cut.FindAll(".wzw-err"));
        Assert.Equal(["Back", "Draft", "Next"], KeyLabels());

        await SetOtherDateAsync(cut, DateIn(21));
        Assert.Empty(cut.FindAll(".wzw-err"));
        await PressAsync(cut, 2);
        Assert.Equal("Where", cut.Find("h1").TextContent);
    }

    [Fact]
    public async Task AJumpForward_CannotGoRoundAStepThatRefuses_ButBackIsAlwaysFree()
    {
        var cut = Render<EventWizardHost>();
        await NameItAsync(cut);
        await PressAsync(cut, 2);
        await SetOtherDateAsync(cut, DateIn(-21));

        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[4].Click());
        Assert.Equal("When", cut.Find("h1").TextContent);
        Assert.Single(cut.FindAll(".wzw-err"));

        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[0].Click());
        Assert.Equal("What kind of class", cut.Find("h1").TextContent);
    }

    [Fact]
    public async Task CancelOnStepOne_LeavesForTheSchedule()
    {
        var cut = Render<EventWizardHost>();
        var nav = Services.GetRequiredService<NavigationManager>();

        await PressAsync(cut, 0);

        Assert.EndsWith("/admin/schedule", nav.Uri);
    }

    // #7317 S5 — «Чернетка» is wired (it saves a Draft through the page's OnSaveDraft). A draft needs only a title, so
    // pressing it with none shows that on step 1 rather than raising a save of an untitled draft.
    [Fact]
    public async Task Draft_WithNoTitle_ShowsTheTitleIsRequired_OnStepOne_AndDoesNotSave()
    {
        EventWizardModel? saved = null;
        var cut = Render<EventWizardHost>(p => p
            .Add(x => x.OnSaveDraft, EventCallback.Factory.Create<EventWizardModel>(this, m => saved = m)));

        await PressAsync(cut, 1); // «Draft», with no title

        Assert.Null(saved);
        Assert.Equal("What kind of class", cut.Find("h1").TextContent);
        Assert.Single(cut.FindAll(".wzt-err"));
    }

    [Fact]
    public async Task Draft_WithATitle_RaisesTheSaveWithTheModel_AndTheHostDoesNotNavigate()
    {
        EventWizardModel? saved = null;
        var nav = Services.GetRequiredService<NavigationManager>();
        var before = nav.Uri;
        var cut = Render<EventWizardHost>(p => p
            .Add(x => x.OnSaveDraft, EventCallback.Factory.Create<EventWizardModel>(this, m => saved = m)));
        await NameItAsync(cut);

        await PressAsync(cut, 1); // «Draft»

        Assert.NotNull(saved);
        Assert.Equal("Практика", saved!.Title);
        Assert.Equal(before, nav.Uri); // the page navigates on a successful save, not the host
    }

    // «Створити заняття» (OnFinish) stays a no-op until the slice that adds the discipline the create command requires.
    [Fact]
    public async Task Finish_IsNotWiredYet_AndDoesNothing()
    {
        var cut = Render<EventWizardHost>(p => p.Add(x => x.Halls, OneHall).Add(x => x.Instructors, OneTeacher));
        var nav = Services.GetRequiredService<NavigationManager>();
        await NameItAsync(cut);
        await PressAsync(cut, 2); // → 2
        await PressAsync(cut, 2); // → 3
        await PressAsync(cut, 2); // → 4
        await PickTeacherAsync(cut);
        await PressAsync(cut, 2); // → 5
        var before = nav.Uri;

        await PressAsync(cut, 2); // «Create class» — deferred

        Assert.Equal(before, nav.Uri);
        Assert.Equal("Review", cut.Find("h1").TextContent);
    }
}

// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Components.Shared;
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

    // Step 1 «Складники практики»: a small (>1) list → the OptionPicker renders inline chips a test can click directly
    // (a single-option list would render statically, with no chip).
    private static readonly IReadOnlyList<FlowOS.Web.Components.Shared.PickerOption<string>> TwoDisciplines =
        [new("hatha", "Хатха-йога"), new("vinyasa", "Віньяса")];

    private async Task PickTeacherAsync(IRenderedComponent<EventWizardHost> cut)
    {
        await cut.InvokeAsync(() => cut.Find(".wzr-row").Click());      // «Веде» is a row that opens the sheet «Хто веде» (board EventTeach)
        await cut.InvokeAsync(() => cut.FindAll(".wzc-item")[0].Click());
        await cut.InvokeAsync(() => Dock.Current!.Keys!.Last().OnClick.InvokeAsync());   // «Обрати»
    }

    // On step 1: pick the single discipline chip (the final publish pass refuses with none).
    private Task PickDisciplineAsync(IRenderedComponent<EventWizardHost> cut) =>
        cut.InvokeAsync(() => cut.FindAll(".opt-chip").First(c => c.TextContent.Contains("Хатха-йога")).Click());

    // Name the class and walk to step 5, picking the required teacher on step 4. Leaves the discipline alone.
    private async Task DriveToReviewAsync(IRenderedComponent<EventWizardHost> cut)
    {
        await NameItAsync(cut);
        await PressAsync(cut, 2); // → 2
        await PressAsync(cut, 2); // → 3
        await PressAsync(cut, 2); // → 4
        await PickTeacherAsync(cut);
        await PressAsync(cut, 2); // → 5
    }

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

    // The choice sheet takes the dock over («Назад · Обрати») and must hand it back: the dock is not a stack, so a sheet that only exits leaves the wizard with no keys at all.
    [Fact]
    public async Task AfterTheLeaderSheetCloses_TheWizardsOwnKeysAreBack()
    {
        var cut = Render<EventWizardHost>(p => p.Add(x => x.Halls, OneHall).Add(x => x.Instructors, OneTeacher));
        await NameItAsync(cut);
        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[3].Click());
        var before = KeyLabels();

        await cut.InvokeAsync(() => cut.Find(".wzr-row").Click());
        Assert.Equal(["Back", "Choose"], KeyLabels());                       // the sheet's own dock
        await cut.InvokeAsync(() => Dock.Current!.Keys!.First().OnClick.InvokeAsync());   // «Назад»

        Assert.Equal(before, KeyLabels());
    }

    // Review of #8180: the wizard's shell leaves the dock with the token it was given. A sheet that put the wizard's keys back with a fresh Enter() would
    // issue a NEW token and turn that Exit into a silent no-op, so a page left after the sheet had been opened and closed kept a dock nobody owned.
    [Fact]
    public async Task AfterTheSheetHasBeenOpenedAndClosed_LeavingTheWizardClearsTheDock()
    {
        var cut = Render<EventWizardHost>(p => p.Add(x => x.Halls, OneHall).Add(x => x.Instructors, OneTeacher));
        await NameItAsync(cut);
        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[3].Click());
        await cut.InvokeAsync(() => cut.Find(".wzr-row").Click());
        await cut.InvokeAsync(() => Dock.Current!.Keys!.First().OnClick.InvokeAsync());   // «Назад» closes the sheet

        await cut.InvokeAsync(() => ((IDisposable)cut.FindComponent<FlowWizardShell>().Instance).Dispose());

        Assert.Null(Dock.Current);
    }

    [Fact]
    public async Task Baseline_DisposingTheWizardAloneClearsTheDock()
    {
        var cut = Render<EventWizardHost>(p => p.Add(x => x.Halls, OneHall).Add(x => x.Instructors, OneTeacher));
        await NameItAsync(cut);
        Assert.NotNull(Dock.Current);

        await cut.InvokeAsync(() => ((IDisposable)cut.FindComponent<FlowWizardShell>().Instance).Dispose());

        Assert.Null(Dock.Current);
    }

    // The sheet must not resurrect a dock the page has already left: closing it after the wizard's shell exited restores nothing.
    [Fact]
    public async Task ASheetDisposedAfterTheWizardIsGone_RestoresNoDock()
    {
        var cut = Render<EventWizardHost>(p => p.Add(x => x.Halls, OneHall).Add(x => x.Instructors, OneTeacher));
        await NameItAsync(cut);
        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[3].Click());
        await cut.InvokeAsync(() => cut.Find(".wzr-row").Click());
        var sheet = cut.FindComponent<EventWizardChoiceSheet>();

        await cut.InvokeAsync(() => ((IDisposable)cut.FindComponent<FlowWizardShell>().Instance).Dispose());
        await cut.InvokeAsync(() => ((IDisposable)sheet.Instance).Dispose());

        Assert.Null(Dock.Current);
    }

    // #7431 S4: the instructor the page just created through «+ Додати інструктора» becomes the leader, once, without a click in the sheet.
    [Fact]
    public async Task TheInstructorAddedFromTheSheet_BecomesTheLeader()
    {
        var added = new StudioInstructorDto(Guid.NewGuid(), "Новий Інструктор", null);
        var cut = Render<EventWizardHost>(p => p.Add(x => x.Halls, OneHall).Add(x => x.Instructors, [added]).Add(x => x.InstructorToSelect, added.Id));
        await NameItAsync(cut);

        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[3].Click());

        Assert.Contains("Новий Інструктор", cut.Find(".wzr-row").TextContent);
    }

    // Review of #8156: choosing the instructor by adding one must clear «оберіть, хто веде» the way a pick in the sheet does — «Далі» with no leader shows the error, the
    // programmatic selection arrives, and the error must go.
    [Fact]
    public async Task TheInstructorAddedFromTheSheet_ClearsTheLeaderRequiredError()
    {
        var added = new StudioInstructorDto(Guid.NewGuid(), "Новий Інструктор", null);
        var cut = Render<EventWizardHost>(p => p.Add(x => x.Halls, OneHall));
        await NameItAsync(cut);
        await cut.InvokeAsync(() => cut.FindAll(".wiz-seg")[3].Click());
        await PressAsync(cut, Dock.Current!.Keys!.Count - 1);   // «Далі» with nobody leading
        Assert.NotEmpty(cut.FindAll(".wzo-err"));

        cut.Render(p => p.Add(x => x.Halls, OneHall).Add(x => x.Instructors, [added]).Add(x => x.InstructorToSelect, added.Id));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".wzo-err")));
        Assert.Contains("Новий Інструктор", cut.Find(".wzr-row").TextContent);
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

    // #7317 — «Створити заняття» (OnFinish) opens the class via OnPublish. The discipline is the only field no leave-rule
    // enforces (a draft may lack it), so the final pass is what refuses publish with none — it lands back on step 1.
    [Fact]
    public async Task Finish_WithNoDiscipline_RefusesOnStepOne_AndDoesNotPublish()
    {
        EventWizardModel? published = null;
        var cut = Render<EventWizardHost>(p => p
            .Add(x => x.Halls, OneHall).Add(x => x.Instructors, OneTeacher).Add(x => x.Disciplines, TwoDisciplines)
            .Add(x => x.OnPublish, EventCallback.Factory.Create<EventWizardModel>(this, m => published = m)));
        await DriveToReviewAsync(cut); // title, hall, teacher — but no discipline

        await PressAsync(cut, 2); // «Create class»

        Assert.Null(published);
        Assert.Equal("What kind of class", cut.Find("h1").TextContent); // jumped back to step 1
        Assert.Single(cut.FindAll(".wzt-err"));                          // the discipline error
    }

    [Fact]
    public async Task Finish_WithADiscipline_PublishesTheModel()
    {
        EventWizardModel? published = null;
        var cut = Render<EventWizardHost>(p => p
            .Add(x => x.Halls, OneHall).Add(x => x.Instructors, OneTeacher).Add(x => x.Disciplines, TwoDisciplines)
            .Add(x => x.OnPublish, EventCallback.Factory.Create<EventWizardModel>(this, m => published = m)));
        await PickDisciplineAsync(cut); // on step 1, before advancing
        await DriveToReviewAsync(cut);

        await PressAsync(cut, 2); // «Create class»

        Assert.NotNull(published);
        Assert.Equal("hatha", published!.Discipline);
    }
}

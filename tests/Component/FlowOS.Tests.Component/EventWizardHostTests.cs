// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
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

    // On step 1: open the part's sheet, pick the discipline and confirm it (the final publish pass refuses with none).
    private async Task PickDisciplineAsync(IRenderedComponent<EventWizardHost> cut)
    {
        await cut.InvokeAsync(() => cut.Find("[data-testid=wizard-part]").Click());
        await cut.InvokeAsync(() => cut.FindAll(".opt-chip").First(c => c.TextContent.Contains("Хатха-йога")).Click());
        await cut.InvokeAsync(() => Dock.Current!.Keys!.Last().OnClick.InvokeAsync());   // «Готово»
    }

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

    // #11697 — the schedule import reads a studio's schedule: a person with no studio is not offered it, a studio host is.
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void TheScheduleImportLink_IsOfferedOnlyToAPersonWithAStudio(bool noStudio, int links)
    {
        var cut = Render<EventWizardHost>(p => p.Add(x => x.NoStudio, noStudio));
        if (noStudio)
            cut.Find(".eqf-all").Click();   // #14115 — with no studio the steps are behind «Усі налаштування»

        Assert.Equal(5, cut.FindAll(".wiz-seg").Count);
        Assert.Equal(links, cut.FindAll("a.wzt-import").Count);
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
        await cut.InvokeAsync(async () => await ((IAsyncDisposable)sheet.Instance).DisposeAsync());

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

    // D52-G1 — a new class picks its day on the calendar: a tap on the day's cell (a past day cannot be tapped, so a past start is reached through a model that opens on a past date).
    private async Task TapDayAsync(IRenderedComponent<EventWizardHost> cut, string date)
    {
        var day = DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var label = day.ToString("dddd, d MMMM yyyy", CultureInfo.CurrentUICulture);
        await cut.InvokeAsync(() => cut.FindAll(".wzdy-cellbox button").First(b => b.GetAttribute("aria-label") == label).Click());
    }

    // A draft that opens on step 2 with a date long gone: its start is already in the past, which the step refuses to leave (D45).
    private IRenderedComponent<EventWizardHost> RenderOnAPastDate()
    {
        var model = EventWizardModel.CreateDefault(new DateTime(2020, 1, 1, 9, 0, 0));
        model.Title = "Практика";
        return Render<EventWizardHost>(p => p.Add(x => x.Resume, model).Add(x => x.ResumeStep, 2));
    }

    [Fact]
    public async Task StepTwo_ShowsItsBody_AndTheDefaultIsAStartThatMayBeLeft()
    {
        var cut = Render<EventWizardHost>();
        await NameItAsync(cut);

        await PressAsync(cut, 2);

        Assert.Equal(7, cut.FindAll(".wzdy-pill").Count);
        Assert.Empty(cut.FindAll(".wzw-err"));
        await PressAsync(cut, 2);
        Assert.Equal("Where", cut.Find("h1").TextContent);
    }

    [Fact]
    public async Task AStartInThePast_StopsNext_ShowsWhy_AndFixingItClearsTheMessageAndLetsTheStepGo()
    {
        var cut = RenderOnAPastDate();

        await PressAsync(cut, 2);

        Assert.Equal("When", cut.Find("h1").TextContent);
        Assert.Single(cut.FindAll(".wzw-err"));
        Assert.Equal(["Back", "Draft", "Next"], KeyLabels());

        await TapDayAsync(cut, DateIn(21));
        Assert.Empty(cut.FindAll(".wzw-err"));
        await PressAsync(cut, 2);
        Assert.Equal("Where", cut.Find("h1").TextContent);
    }

    [Fact]
    public async Task AJumpForward_CannotGoRoundAStepThatRefuses_ButBackIsAlwaysFree()
    {
        var cut = RenderOnAPastDate();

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

        Assert.EndsWith("/me/feed?group=studio&view=all", nav.Uri);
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

    // ── #7373 — the weekly online limit: the indicator on step 3 and the dock key «Активувати Pro» (D17-Q2…Q4) ──

    private static readonly OnlineWeekQuota TakenWeek = new(1, false, new DateOnly(2026, 10, 19));

    private FakeOnlineWeekQuotaClient Quota => (FakeOnlineWeekQuotaClient)Services.GetRequiredService<IOnlineWeekQuotaClient>();

    private IRenderedComponent<EventWizardHost> RenderLimited(OnlineWeekQuota? answer, TenantId? tenant = null)
    {
        Quota.Answer = answer;
        return Render<EventWizardHost>(p => p.Add(x => x.Halls, OneHall).Add(x => x.OwnerTenant, tenant ?? TenantId.New()));
    }

    private async Task GoToStepThreeAsync(IRenderedComponent<EventWizardHost> cut)
    {
        await NameItAsync(cut);
        await PressAsync(cut, 2); // → 2
        await PressAsync(cut, 2); // → 3
    }

    private Task ChooseFormatAsync(IRenderedComponent<EventWizardHost> cut, int index) =>
        cut.InvokeAsync(() => cut.FindAll(".seg")[0].QuerySelectorAll(".seg-item")[index].Click());

    [Fact]
    public async Task ATakenWeek_TurnsNextIntoActivatePro_AndKeepsTheDraft()
    {
        var cut = RenderLimited(TakenWeek);
        await GoToStepThreeAsync(cut);
        var offline = KeyLabels();

        await ChooseFormatAsync(cut, 1); // Online

        var online = KeyLabels();
        Assert.Equal("Activate Pro", online[2]);
        Assert.NotEqual(offline[2], online[2]);
        Assert.Equal(offline[1], online[1]);
        Assert.NotEmpty(cut.FindAll(".wzq--taken"));
    }

    [Fact]
    public async Task AFreeWeek_ShowsTheIndicator_AndLeavesNext()
    {
        var cut = RenderLimited(new OnlineWeekQuota(1, true, new DateOnly(2026, 10, 19)));
        await GoToStepThreeAsync(cut);
        var offline = KeyLabels();

        await ChooseFormatAsync(cut, 1);

        Assert.Equal(offline, KeyLabels());
        Assert.NotEmpty(cut.FindAll(".wzq"));
        Assert.Empty(cut.FindAll(".wzq--taken"));
    }

    [Fact]
    public async Task ChangingTheFormatToOffline_RestoresNext_AndDropsTheIndicator()
    {
        var cut = RenderLimited(TakenWeek);
        await GoToStepThreeAsync(cut);
        var offline = KeyLabels();
        await ChooseFormatAsync(cut, 1);

        await ChooseFormatAsync(cut, 0); // Offline

        Assert.Equal(offline, KeyLabels());
        Assert.Empty(cut.FindAll(".wzq"));
    }

    [Fact]
    public async Task AProOwner_HasNoIndicator_AndNextStays()
    {
        var cut = RenderLimited(new OnlineWeekQuota(null, true, default));
        await GoToStepThreeAsync(cut);
        var offline = KeyLabels();

        await ChooseFormatAsync(cut, 2); // Online + offline

        Assert.Equal(offline, KeyLabels());
        Assert.Empty(cut.FindAll(".wzq"));
    }

    [Fact]
    public async Task ActivatePro_LeavesForTheTariff_AndTheWizardOpensAgainWhereItWas()
    {
        var tenant = TenantId.New();
        var cut = RenderLimited(TakenWeek, tenant);
        await GoToStepThreeAsync(cut);
        await ChooseFormatAsync(cut, 1);

        await PressAsync(cut, 2);

        Assert.EndsWith("/settings", Services.GetRequiredService<NavigationManager>().Uri);

        var again = Render<EventWizardHost>(p => p.Add(x => x.Halls, OneHall).Add(x => x.OwnerTenant, tenant));
        Assert.Equal("step", again.FindAll(".wiz-seg")[2].GetAttribute("aria-current"));
        Assert.Equal("Activate Pro", KeyLabels()[2]);
    }

    [Fact]
    public async Task AnotherStudiosWizard_DoesNotTakeWhatWasKeptForActivatePro()
    {
        var cut = RenderLimited(TakenWeek);
        await GoToStepThreeAsync(cut);
        await ChooseFormatAsync(cut, 1);
        await PressAsync(cut, 2);

        var other = Render<EventWizardHost>(p => p.Add(x => x.Halls, OneHall).Add(x => x.OwnerTenant, TenantId.New()));

        Assert.Equal("step", other.FindAll(".wiz-seg")[0].GetAttribute("aria-current"));
    }

    [Fact]
    public async Task ASeries_AsksAboutTheWholeSeries_FromItsFirstStart()
    {
        var studio = Services.GetRequiredService<StudioTime>();
        var model = EventWizardModel.CreateDefault(studio, new DateTimeOffset(2026, 10, 14, 9, 0, 0, TimeSpan.Zero));
        model.Title = "Практика";
        model.SetFormat(EventFormat.Online);
        model.SetPickedDays(Enumerable.Range(0, 6).Select(w => model.Date.AddDays(7 * w)), model.Date);

        var cut = Render<EventWizardHost>(p => p.Add(x => x.Resume, model).Add(x => x.ResumeStep, 3).Add(x => x.OwnerTenant, TenantId.New()));
        cut.WaitForAssertion(() => Assert.Single(Quota.Calls));
        await Task.CompletedTask;

        // D52-G1 — the read gets the exact starts of the picked days, no rule to expand: the weeks it counts are the weeks the save will count.
        var call = Assert.Single(Quota.Calls);
        Assert.Null(call.Series);
        Assert.Equal(model.StartsLocal.Select(studio.FromWallClock), call.Starts);
        Assert.Equal(6, call.Starts.Count);
    }

    [Fact]
    public async Task AClassOfferedToAStudio_IsNotCounted()
    {
        var studio = Services.GetRequiredService<StudioTime>();
        var model = EventWizardModel.CreateDefault(studio, new DateTimeOffset(2026, 10, 14, 9, 0, 0, TimeSpan.Zero));
        model.SetFormat(EventFormat.Online);
        model.SetOrganiser(EventOrganiser.RequestStudio);

        var cut = Render<EventWizardHost>(p => p.Add(x => x.Resume, model).Add(x => x.ResumeStep, 3).Add(x => x.OwnerTenant, TenantId.New()));
        await Task.CompletedTask;

        Assert.Empty(Quota.Calls);
        Assert.Empty(cut.FindAll(".wzq"));
    }

    // D52-B1 (#10300) — a NEW class opens with the space's «cancel if too few bookings» rule on step 4 (only while the flag is on), the minimum held to the hall's seats.
    private static readonly IReadOnlyList<HallDto> SmallHall = [new(Guid.NewGuid(), "Малий зал", 2, null, null, [])];

    private async Task<IRenderedComponent<EventWizardHost>> RenderOnStepFourAsync(bool flagOn, MinBookingsRule? spaceDefault, IReadOnlyList<HallDto> halls)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(flagOn
            ? new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingMinBookingsCancel)
            : new OnlyReleaseFlagGate());
        var cut = Render<EventWizardHost>(p => p
            .Add(x => x.Halls, halls)
            .Add(x => x.Instructors, OneTeacher)
            .Add(x => x.MinBookingsDefault, spaceDefault));
        await NameItAsync(cut);
        await PressAsync(cut, 2);
        await PressAsync(cut, 2);
        await PressAsync(cut, 2);
        return cut;
    }

    [Fact]
    public async Task ANewClass_OpensWithTheSpacesMinBookingsRule_WhileTheFlagIsOn()
    {
        var cut = await RenderOnStepFourAsync(flagOn: true, new MinBookingsRule(5, 12), OneHall);

        Assert.Equal("Cancel", cut.Find(".wzo-mb .seg-on").TextContent.Trim());
        Assert.Contains("5", cut.Find(".wzo-mb-row--count").TextContent);
        Assert.Contains("12", cut.Find(".wzo-mb-note").TextContent);
    }

    // #13155: a new class the teacher puts in a rented hall is reminded at that studio's hours, so the wizard reads the hours of the studio she picked.
    [Fact]
    public void ARentedHallsStudio_GivesTheWizardItsReminderHours_AndNoHallGivesTheEditedClassesOwn()
    {
        var studio = Guid.NewGuid();
        var model = new EventWizardModel();
        model.SetOrganiser(EventOrganiser.Self);
        var cut = Render<EventWizardHost>(p => p
            .Add(x => x.Existing, model)
            .Add(x => x.RentedHallHours, 3)
            .Add(x => x.RentalReminderHours, new Dictionary<Guid, int> { [studio] = 12 }));
        var host = cut.Instance;

        Assert.Equal(3, host.HallHours);

        model.SetRental(studio, Guid.NewGuid());
        Assert.Equal(12, host.HallHours);

        model.SetRental(Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(3, host.HallHours);
    }

    [Fact]
    public async Task ANewClass_WithNoSpaceDefault_StartsWithNothing()
    {
        var cut = await RenderOnStepFourAsync(flagOn: true, spaceDefault: null, OneHall);

        Assert.Equal("Nothing", cut.Find(".wzo-mb .seg-on").TextContent.Trim());
    }

    [Fact]
    public async Task TheSpacesRule_IsNotApplied_WhileTheFlagIsOff()
    {
        var cut = await RenderOnStepFourAsync(flagOn: false, new MinBookingsRule(5, 12), OneHall);

        Assert.Empty(cut.FindAll(".wzo-mb"));
    }

    [Fact]
    public async Task TheSpacesMinimum_IsHeldToTheHallsSeats()
    {
        var cut = await RenderOnStepFourAsync(flagOn: true, new MinBookingsRule(5, 3), SmallHall);

        Assert.Contains("2", cut.Find(".wzo-mb-row--count").TextContent);
        Assert.DoesNotContain("5", cut.Find(".wzo-mb-row--count").TextContent);
    }

    // ── D47-P3 (#10828 layer 3d-3): the time field of step 2 strikes what the hall has taken on the chosen day ──

    private FakeHallBusyClient HallBusy => (FakeHallBusyClient)Services.GetRequiredService<FlowOS.Web.Leasing.IHallBusyClient>();

    [Fact]
    public async Task StepTwo_AsksTheHallForTheChosenDay_AndTheTimeFieldStrikesTheTakenChips()
    {
        HallBusy.TakeEveryDay(new TimeOnly(18, 0), new TimeOnly(18, 45), "Pilates для спини");
        var cut = RenderLimited(answer: null);
        await NameItAsync(cut);

        await PressAsync(cut, 2);

        var asked = Assert.Single(HallBusy.Asked);
        Assert.Equal(OneHall[0].Id, asked.Hall);
        Assert.Null(asked.Excluded);
        cut.Find(".ftf-trigger").Click();
        cut.FindAll(".ftf-period")[2].Click();
        var taken = cut.FindAll(".ftf-chip").First(c => c.TextContent == "18:15");
        Assert.Contains("ftf-chip--busy", taken.ClassList);
        Assert.Equal("true", taken.GetAttribute("aria-disabled"));
        // The wizard's default length is 60 minutes: 17:30 would run into the class at 18:00.
        Assert.Contains("ftf-chip--cross", cut.FindAll(".ftf-chip").First(c => c.TextContent == "17:30").ClassList);
    }

    // A day the hall has answered for is not asked again when the person goes back and forth.
    [Fact]
    public async Task ADayAlreadyAnswered_IsNotAskedAgain()
    {
        var cut = RenderLimited(answer: null);
        await NameItAsync(cut);

        await PressAsync(cut, 2);
        await PressAsync(cut, 0);
        await PressAsync(cut, 2);

        Assert.Single(HallBusy.Asked);
    }

    // No hall, no ask: a class that has not chosen where it is (or is online) has nothing to strike out.
    [Fact]
    public async Task WithNoHall_NothingIsAsked_AndNoChipIsMarked()
    {
        var cut = Render<EventWizardHost>(p => p.Add(x => x.OwnerTenant, TenantId.New()));
        await NameItAsync(cut);

        await PressAsync(cut, 2);

        Assert.Empty(HallBusy.Asked);
        cut.Find(".ftf-trigger").Click();
        Assert.Empty(cut.FindAll(".ftf-chip--busy"));
        Assert.Empty(cut.FindAll(".ftf-legend"));
    }

    // The marks are advice: a read that fails draws none and the step still works.
    [Fact]
    public async Task AFailedRead_DrawsNoMarks_AndTheStepStillWorks()
    {
        HallBusy.Throws = true;
        var cut = RenderLimited(answer: null);
        await NameItAsync(cut);

        await PressAsync(cut, 2);

        Assert.Equal("When", cut.Find("h1").TextContent);
        cut.Find(".ftf-trigger").Click();
        Assert.Empty(cut.FindAll(".ftf-chip--busy"));
        Assert.Empty(cut.FindAll(".ftf-legend"));
    }

    // D52-X42: a series asks the hall for EVERY chosen day, and the field says on how many of them a time is taken.
    [Fact]
    public async Task ASeries_AsksEveryChosenDay_AndTheDaysLineCountsThem()
    {
        HallBusy.TakeEveryDay(new TimeOnly(18, 0), new TimeOnly(18, 45), "Pilates для спини");
        var cut = RenderLimited(answer: null);
        await NameItAsync(cut);
        await PressAsync(cut, 2);

        // A weekday pill and a span of four weeks: the same weekday, four times (the days the rule draws).
        await cut.InvokeAsync(() => cut.FindAll(".wzdy-pill")[0].Click());
        await cut.InvokeAsync(() => cut.FindAll(".wzdy-chip").Single(c => c.TextContent == "4 weeks").Click());

        // One read per month the four weeks touch, never one per day (#7661).
        Assert.InRange(HallBusy.Asked.Count, 1, 2);
        Assert.Equal(HallBusy.Asked.Count, HallBusy.Asked.Select(a => a.Day).Distinct().Count());
        Assert.All(HallBusy.Asked, a => Assert.Equal(1, a.Day.Day));
        cut.Find(".ftf-trigger").Click();
        cut.FindAll(".ftf-period")[2].Click();
        cut.FindAll(".ftf-chip").First(c => c.TextContent == "18:15").Click();
        Assert.Matches(@"^Taken on (\d+) of \1 days: ", cut.Find(".ftf-err").TextContent.Trim());
        Assert.DoesNotMatch(@"^Taken on 1 of 1 days", cut.Find(".ftf-err").TextContent.Trim());
    }

    // D52-X42: the evening tab begins at the host's «Вечір з»; it is read once per hall.
    [Fact]
    public async Task TheHostsEveningFrom_MovesTheEveningTab_AndIsReadOncePerHall()
    {
        HallBusy.EveningFrom = 19 * 60;
        var cut = RenderLimited(answer: null);
        await NameItAsync(cut);

        await PressAsync(cut, 2);
        await PressAsync(cut, 0);
        await PressAsync(cut, 2);

        Assert.Single(HallBusy.EveningAsked);
        cut.Find(".ftf-trigger").Click();
        cut.FindAll(".ftf-period")[2].Click();
        Assert.Equal("19:00", cut.FindAll(".ftf-chip")[0].TextContent);
    }

    // No terms, no «Вечір з»: the evening begins at 17:00.
    [Fact]
    public async Task WithNoTerms_TheEveningBeginsAtSeventeen()
    {
        var cut = RenderLimited(answer: null);
        await NameItAsync(cut);

        await PressAsync(cut, 2);

        cut.Find(".ftf-trigger").Click();
        cut.FindAll(".ftf-period")[2].Click();
        Assert.Equal("17:00", cut.FindAll(".ftf-chip")[0].TextContent);
    }
}

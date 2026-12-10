using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Pages.Practitioner.LearningPaths;
using FlowOS.Web.Components;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Admin.LearningPaths;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.People;
using FlowOS.Web.Practitioner;
using FlowOS.Modules.Practitioner.Application.Queries;
using NSubstitute;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class CreateLearningPathPageTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeLearningPathClient _learningPathClient = new();
    private readonly FakeStepContent _stepContent = new();
    private readonly FakePlanSeries _series = new();
    private readonly IPractitionerClient _practitioners = Substitute.For<IPractitionerClient>();

    public CreateLearningPathPageTests()
    {
        Services.AddSingleton<ILearningPathClient>(_learningPathClient);
        Services.AddSingleton<ILearningPathStepContent>(_stepContent);
        Services.AddSingleton<IPlanSeriesClient>(_series);
        Services.AddSingleton(_practitioners);
        _practitioners.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns((PractitionerProfileDto?)null);
        var people = Substitute.For<IPeopleClient>();
        people.GetSpacePeopleAsync(Arg.Any<TenantId>(), Arg.Any<PeopleQuery>(), Arg.Any<CancellationToken>())
            .Returns(new PeoplePageDto([], 0, new PeopleCountsDto(0, 0, 0, 0, 0)));
        people.GetTeacherPeopleAsync(Arg.Any<PlatformActorId>(), Arg.Any<PeopleQuery>(), Arg.Any<CancellationToken>())
            .Returns(new PeoplePageDto([], 0, new PeopleCountsDto(0, 0, 0, 0, 0)));
        Services.AddSingleton(people);
    }

    [Fact]
    public void Should_Show_Validation_Error_When_Title_Missing_On_Submit()
    {
        var cut = RenderPage();

        cut.Find("form").Submit();

        Assert.Contains("Title is required", cut.Markup);
    }

    // #6198 — Slug has no input of its own; it is derived from Title on every keystroke (DeriveSlug).
    // A punctuation-only title derives to nothing via the transliterate-then-strip regex, and
    // LearningPathSlugs.Derive falls back to a short random slug rather than leaving [Required] to
    // block the submit with no field left to show a ValidationMessage next to.
    [Fact]
    public void Should_Fall_Back_To_A_Generated_Slug_When_Title_Derives_To_Nothing()
    {
        var cut = RenderPage();

        cut.Find("input[name=lp-title]").Change("!!!");
        cut.Find("form").Submit();

        Assert.True(_learningPathClient.Created);
        Assert.StartsWith("path-", _learningPathClient.LastCreatedSlug);
    }

    [Fact]
    public void Should_Create_And_Navigate_To_Edit_Route_On_Save()
    {
        var cut = RenderPage();

        cut.Find("input[name=lp-title]").Change("Yoga for beginners");
        cut.Find("form").Submit();

        Assert.True(_learningPathClient.Created);
        Assert.Equal("yoga-for-beginners", _learningPathClient.LastCreatedSlug);
        var nav = Services.GetRequiredService<NavigationManager>();
        // Board LearningPlanNew (#12528; replaces LearningPlansCreated): «Створити» opens the new plan's own sheet, where its steps are added.
        Assert.EndsWith($"/admin/learning-paths/{_learningPathClient.LastCreatedId}", nav.Uri);
    }

    // Board LearningPlanNew (D52-J1, J2, J5): the form below the name asks the form and the audience; a Steps plan for everyone is the default and sends nothing else.
    [Fact]
    public void TheNewPlanForm_DefaultsToAStepsPlanForEveryone()
    {
        var cut = RenderPage();

        cut.Find("input[name=lp-title]").Change("Yoga for beginners");
        cut.Find("form").Submit();

        Assert.Equal(PathForm.Steps, _learningPathClient.LastCreatedPlan!.Value.Form.Form);
        Assert.Null(_learningPathClient.LastCreatedPlan!.Value.Audience);
        Assert.Equal((null, null), _learningPathClient.LastDisciplines);
    }

    // Review of #12533: the discipline travels in the create command itself — a refused discipline must not leave a plan behind with the fields gone from the form.
    [Fact]
    public void TheChosenDiscipline_TravelsInTheCreateCall()
    {
        var cut = RenderPage();

        cut.Find("input[name=lp-title]").Change("Vinyasa basics");
        cut.FindAll("button:contains('Vinyasa')").First().Click();
        cut.Find("form").Submit();

        Assert.Equal(("Vinyasa", null), _learningPathClient.LastDisciplines);
    }

    // Board LearningPlanDetail (D52-J1, J2): the plan sheet names the discipline under the title; with a student on the plan the form is a fact and the discipline is fixed.
    [Fact]
    public void ThePlanSheet_NamesTheDiscipline_AndFixesTheFormOnceAStudentIsIn()
    {
        var id = Guid.NewGuid();
        _learningPathClient.SeedForEdit(id, []);
        _learningPathClient.SeededDiscipline = "Vinyasa";
        _learningPathClient.SeededLocked = true;

        var cut = RenderEditPage(id);

        Assert.Contains("Vinyasa", cut.Find("[data-testid=plan-sub]").TextContent);
        Assert.Contains("steps", cut.Find("[data-testid=plan-form-fact]").TextContent);
        Assert.Contains("there are students already", cut.Find("[data-testid=plan-form-hint]").TextContent);
        Assert.Empty(cut.FindAll(".seg-item"));
    }

    [Fact]
    public void ChangingTheFormOfAPlanWithNoStudents_IsSavedAsTheNewForm()
    {
        var id = Guid.NewGuid();
        _learningPathClient.SeedForEdit(id, []);
        var cut = RenderEditPage(id);

        cut.FindAll(".seg-item").First(b => b.TextContent.Trim() == "hours").Click();
        cut.Find("form").Submit();

        Assert.Equal(PathForm.Hours, _learningPathClient.LastFormChange!.Value.Form.Form);
    }

    [Fact]
    public void ANewDisciplineOnAnExistingPlan_IsSavedThroughSetDisciplines()
    {
        var id = Guid.NewGuid();
        _learningPathClient.SeedForEdit(id, []);
        var cut = RenderEditPage(id);

        cut.FindAll("button:contains('Vinyasa')").First().Click();
        cut.Find("form").Submit();

        Assert.Equal(("Vinyasa", null), _learningPathClient.LastDisciplines);
    }

    [Fact]
    public void TheStudentsOfAPlan_ShowTwoRowsAndTheRestOnRequest()
    {
        var id = Guid.NewGuid();
        _learningPathClient.SeedForEdit(id, []);
        foreach (var (name, done) in new[] { ("Olga Koval", 3), ("Iryna Moroz", 1), ("Taras Lis", 0) })
            _learningPathClient.SeededStudents.Add(new LearningPathEnrollmentView(Guid.NewGuid(), Guid.NewGuid(), name, "Active", Stamp, null, 8, done));

        var cut = RenderEditPage(id);

        Assert.Contains("Students · 3", cut.Markup);
        Assert.Equal(2, cut.FindAll(".lpst-row").Count);
        Assert.Contains("3 of 8", cut.Markup);
        cut.Find(".lpst-more").Click();
        Assert.Equal(3, cut.FindAll(".lpst-row").Count);
        Assert.Empty(cut.FindAll(".lpst-more"));
    }

    // Board LearningPlanLevels (D52-J3): before the first student the levels are named in place and «+ Додати рівень» adds one; saving sends the new form spec.
    [Fact]
    public void ALevelsPlanWithNoStudents_RenamesAndAddsLevels_AndSavesThem()
    {
        var id = Guid.NewGuid();
        _learningPathClient.SeedForEdit(id, []);
        _learningPathClient.SeededForm = nameof(PathForm.Levels);
        var cut = RenderEditPage(id);

        Assert.Empty(cut.FindAll(".lpe-steps-head"));
        cut.Find("input[name=lpf-level-1]").Change("Basic");
        cut.Find("[data-testid=plan-add-level]").Click();
        cut.Find("form").Submit();

        Assert.Equal(["A", "Basic", "Level 3"], _learningPathClient.LastFormChange!.Value.Form.Levels);
    }

    [Fact]
    public void ALevelsPlanSavedUnchanged_SendsNoFormChange()
    {
        var id = Guid.NewGuid();
        _learningPathClient.SeedForEdit(id, []);
        _learningPathClient.SeededForm = nameof(PathForm.Levels);
        var cut = RenderEditPage(id);

        cut.Find("form").Submit();

        Assert.Null(_learningPathClient.LastFormChange);
    }

    // Board LearningPlanLevels: once a student is in, the levels are facts, each row names the student's level, and the row raises it.
    [Fact]
    public void ALockedLevelsPlan_ShowsEachStudentsLevel_AndRaisesItFromTheRow()
    {
        var id = Guid.NewGuid();
        var enrollment = Guid.NewGuid();
        _learningPathClient.SeedForEdit(id, []);
        _learningPathClient.SeededForm = nameof(PathForm.Levels);
        _learningPathClient.SeededLocked = true;
        _learningPathClient.SeededStudents.Add(new LearningPathEnrollmentView(enrollment, Guid.NewGuid(), "Olga Koval", "Active", Stamp, null, 0, 0, LevelIndex: 0));
        var cut = RenderEditPage(id);

        Assert.Empty(cut.FindAll("input[name^=lpf-level]"));
        Assert.Contains("1 · A", cut.Find("[data-testid=plan-levels]").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=plan-add-level]"));
        cut.Find("[data-testid=plan-student-row]").Click();
        cut.FindAll("[data-testid=plan-raise] button").Single(b => b.TextContent.Contains("Raise to: B")).Click();

        Assert.Equal([(enrollment, 1)], _learningPathClient.Raises);
    }

    [Fact]
    public void AStudentOnTheTopLevel_HasNoRowToRaise()
    {
        var id = Guid.NewGuid();
        _learningPathClient.SeedForEdit(id, []);
        _learningPathClient.SeededForm = nameof(PathForm.Levels);
        _learningPathClient.SeededLocked = true;
        _learningPathClient.SeededStudents.Add(new LearningPathEnrollmentView(Guid.NewGuid(), Guid.NewGuid(), "Olga Koval", "Active", Stamp, null, 0, 0, LevelIndex: 1));
        var cut = RenderEditPage(id);

        Assert.Empty(cut.FindAll("[data-testid=plan-student-row]"));
        Assert.Contains("B", cut.Find(".lpst-progress").TextContent);
    }

    // Board LearningPlanHours (D52-J4): the goal in hours, set before the first student; each student's hours against it.
    [Fact]
    public void AnHoursPlan_SavesANewGoal_AndCountsEachStudentsHours()
    {
        var id = Guid.NewGuid();
        _learningPathClient.SeedForEdit(id, []);
        _learningPathClient.SeededForm = nameof(PathForm.Hours);
        _learningPathClient.SeededDiscipline = "Vinyasa";
        _learningPathClient.SeededStudents.Add(new LearningPathEnrollmentView(Guid.NewGuid(), Guid.NewGuid(), "Olga Koval", "Active", Stamp, null, 0, 0, HoursMinutes: 180));
        var cut = RenderEditPage(id);

        Assert.Contains("3 of 10 h", cut.Find(".lpst-progress").TextContent);
        Assert.Contains("Vinyasa", cut.Find("[data-testid=plan-hours-hint]").TextContent);
        cut.Find("input[name=lpf-hours]").Change("40");
        cut.Find("form").Submit();

        Assert.Equal(40 * 60, _learningPathClient.LastFormChange!.Value.Form.HoursGoalMinutes);
    }

    // Board LearningPlanPersonal (D52-J5): a personal plan has no list of students, only the line that says who sees it.
    [Fact]
    public void APersonalPlan_NamesWhoSeesIt_AndHasNoStudentList()
    {
        var id = Guid.NewGuid();
        _learningPathClient.SeedForEdit(id, []);
        _learningPathClient.SeededAudience = EnrollmentSubject.OfActor(PlatformActorId.From(Guid.NewGuid()));
        _learningPathClient.SeededStudents.Add(new LearningPathEnrollmentView(Guid.NewGuid(), Guid.NewGuid(), "Not shown", "Active", Stamp, null, 1, 0));

        var cut = RenderEditPage(id);

        Assert.Contains("Only Olga Koval sees this plan.", cut.Find("[data-testid=plan-personal-note]").TextContent);
        Assert.Empty(cut.FindAll(".lpst-row"));
        Assert.Contains("for Olga Koval", cut.Find("[data-testid=plan-sub]").TextContent);
    }

    // A plan keeps its discipline even when the teacher's own list no longer has it: the sheet still names it.
    [Fact]
    public void AStoredDiscipline_StaysNamedWhenTheTeacherNoLongerListsIt()
    {
        var actorId = Guid.NewGuid();
        var profile = new PractitionerProfileDto(Guid.NewGuid(), actorId, "Teacher", "teacher", "Active", [new DisciplineDto("Hatha", "Yoga", "Earth")], [], null, null, Stamp);
        _practitioners.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(profile);
        var planId = Guid.NewGuid();
        _learningPathClient.SeedForEdit(planId, []);
        _learningPathClient.SeededDiscipline = "Vinyasa";

        var cut = RenderTeacherPage(actorId, planId);

        Assert.Contains("Vinyasa", cut.Find("[data-testid=plan-sub]").TextContent);
    }

    [Fact]
    public void ChoosingLevels_CreatesALevelsPlan_AndTheHintSaysTheFormIsFixedAfterTheFirstStudent()
    {
        var cut = RenderPage();

        cut.Find("input[name=lp-title]").Change("Hatha levels");
        cut.FindAll(".seg-item").First(b => b.TextContent.Trim() == "levels").Click();
        Assert.Contains("cannot be changed after the first student", cut.Find("[data-testid=plan-form-hint]").TextContent);
        cut.Find("form").Submit();

        var form = _learningPathClient.LastCreatedPlan!.Value.Form;
        Assert.Equal(PathForm.Levels, form.Form);
        Assert.Equal(["Beginner", "Intermediate", "Advanced"], form.Levels);
    }

    [Fact]
    public void APlanForOneStudent_NeedsTheStudent_AndNothingIsCreatedWithout()
    {
        var cut = RenderPage();

        cut.Find("input[name=lp-title]").Change("English B1");
        cut.FindAll(".seg-item").First(b => b.TextContent.Trim() == "One student").Click();
        Assert.Contains("only this student sees it", cut.Find("[data-testid=plan-audience-hint]").TextContent);
        cut.Find("form").Submit();

        Assert.False(_learningPathClient.Created);
        Assert.Contains("Choose the student", cut.Markup);
    }

    // #7392 (D20-L3, boards LearningPlanEdit / LearningPlanStep): «Закривається заняттям» — «Вручну» by default, a taxonomy discipline closes the step by an attended class.
    [Fact]
    public void A_Step_Is_Closed_By_Hand_Until_A_Discipline_Is_Chosen_And_The_Choice_Is_Saved()
    {
        var cut = RenderEmptyPlan();
        cut.Find("button:contains('Add step')").Click();
        cut.Find("input[name=lpe-step-title-0]").Change("First class");
        Assert.Equal("true", cut.Find(".lpe-step-closing .seg-item:contains('By hand')").GetAttribute("aria-checked"));
        Assert.Contains("You close this step yourself", cut.Find("[data-testid=plan-step-closing-hint]").TextContent);

        cut.Find(".lpe-step-closing .seg-item:contains('By discipline')").Click();
        cut.Find(".lpe-step-closing button:contains('Vinyasa')").Click();
        Assert.Contains("a class of this discipline", cut.Find("[data-testid=plan-step-closing-hint]").TextContent);
        cut.Find("form").Submit();

        Assert.Equal("Vinyasa", Assert.Single(_learningPathClient.AddedDisciplines));
    }

    [Fact]
    public void A_Step_With_No_Discipline_Is_Saved_Without_One()
    {
        var cut = RenderEmptyPlan();
        cut.Find("button:contains('Add step')").Click();
        cut.Find("input[name=lpe-step-title-0]").Change("Reading");
        cut.Find("form").Submit();

        Assert.Null(Assert.Single(_learningPathClient.AddedDisciplines));
    }

    [Fact]
    public void Should_Add_Step_Locally_And_Persist_It_On_Save()
    {
        var cut = RenderEmptyPlan();
        cut.Find("button:contains('Add step')").Click();
        cut.Find("input[name=lpe-step-title-0]").Change("Intro class");
        cut.Find("form").Submit();

        Assert.Single(_learningPathClient.AddedSteps);
        Assert.Equal("Intro class", _learningPathClient.AddedSteps[0].Title);
    }

    [Fact]
    public void Should_Preserve_Inputs_When_Api_Returns_Error()
    {
        _learningPathClient.ThrowOnCreate = true;
        var cut = RenderPage();

        cut.Find("input[name=lp-title]").Change("Yoga for beginners");
        cut.Find("form").Submit();

        Assert.Equal("Yoga for beginners", cut.Find("input[name=lp-title]").GetAttribute("value"));
        Assert.Contains("unexpected error", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Should_Show_Forbidden_When_No_Tenant()
    {
        var cut = RenderPage(includeTenant: false);

        Assert.Contains("Access unavailable", cut.Markup);
    }

    [Fact]
    public void Should_Hide_Preset_Picker_In_Edit_Mode_Even_With_Zero_Steps()
    {
        var pathId = Guid.NewGuid();
        _learningPathClient.SeedForEdit(pathId, []);

        var cut = RenderEditPage(pathId);

        Assert.Empty(cut.FindAll("button.lpe-preset"));
    }

    // #6198 — the field has no input in create mode (the tests above), but the URL a published path
    // already lives at is real information, so it still shows — read-only — once Id is set.
    [Fact]
    public void Should_Show_Slug_ReadOnly_In_Edit_Mode()
    {
        var pathId = Guid.NewGuid();
        _learningPathClient.SeedForEdit(pathId, []);

        var cut = RenderEditPage(pathId);

        var slugInput = cut.Find("input[name=lp-slug]");
        Assert.Equal("yoga-for-beginners", slugInput.GetAttribute("value"));
        Assert.True(slugInput.HasAttribute("disabled"));
    }

    // #6198 — the whole point: nothing to type a slug into before there is a title to derive one from.
    [Fact]
    public void Should_Not_Show_Slug_Field_In_Create_Mode()
    {
        var cut = RenderPage();

        Assert.Empty(cut.FindAll("input[name=lp-slug]"));
    }

    // Board LearningPlanDetail (PR #12568): no «Назад» in the dock, «Кроки · N» over «Крок N», the order as text keys, and the plan's address in place of the slug.
    [Fact]
    public void ThePlanPage_FollowsTheBoard_NoBackKey_NumberedSteps_TextOrderKeys()
    {
        var pathId = Guid.NewGuid();
        _learningPathClient.SeedForEdit(pathId, [new PathStepDto(Guid.NewGuid(), 1, "First", null, true), new PathStepDto(Guid.NewGuid(), 2, "Second", null, false)]);

        var cut = RenderEditPage(pathId);

        var keys = Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current!.Keys!;
        Assert.DoesNotContain(keys, k => k.Label == "Back");
        Assert.Contains(keys, k => k.Label == "Save");
        Assert.InRange(keys.Count, 1, 3);
        Assert.Equal("Steps · 2", cut.Find(".lpe-steps-label").TextContent.Trim());
        Assert.Equal(["Step 1", "Step 2"], cut.FindAll(".lpe-step-number").Select(l => l.TextContent.Trim()));
        Assert.True(cut.FindAll("[data-testid=plan-step-up]")[0].HasAttribute("disabled"));
        Assert.True(cut.FindAll("[data-testid=plan-step-down]")[^1].HasAttribute("disabled"));
        Assert.Contains("Plan address", cut.Markup);

        cut.FindAll("[data-testid=plan-step-down]")[0].Click();

        Assert.Equal("Second", cut.Find("input[name=lpe-step-title-0]").GetAttribute("value"));
    }

    [Fact]
    public void Should_Remove_Step_Via_Save_In_Edit_Mode()
    {
        var pathId = Guid.NewGuid();
        var keptStep = new PathStepDto(Guid.NewGuid(), 1, "Keep this", null, false);
        var removedStep = new PathStepDto(Guid.NewGuid(), 2, "Remove this", null, false);
        _learningPathClient.SeedForEdit(pathId, [keptStep, removedStep]);

        var cut = RenderEditPage(pathId);

        // The second step row's remove (✕) button — rows render in order, so its selector is the last one.
        cut.FindAll("[data-testid=plan-step-remove]")[^1].Click();
        cut.Find("form").Submit();

        Assert.Contains(removedStep.Id, _learningPathClient.RemovedStepIds);
        Assert.DoesNotContain(keptStep.Id, _learningPathClient.RemovedStepIds);
    }

    // #7392 — a step that already exists changes only its discipline: named, cleared, and left alone when nothing changed.
    [Fact]
    public void Changing_The_Discipline_Of_An_Existing_Step_Is_Saved_And_An_Untouched_One_Is_Not()
    {
        var pathId = Guid.NewGuid();
        var first = new PathStepDto(Guid.NewGuid(), 1, "First", null, false, "Vinyasa");
        var second = new PathStepDto(Guid.NewGuid(), 2, "Second", null, false);
        _learningPathClient.SeedForEdit(pathId, [first, second]);

        var cut = RenderEditPage(pathId);
        cut.FindAll(".lpe-step-closing")[1].QuerySelector(".seg-item:nth-child(2)")!.Click();
        cut.FindAll(".lpe-step-closing")[1].QuerySelector("button:contains('Hatha')")!.Click();
        cut.Find("form").Submit();

        var change = Assert.Single(_learningPathClient.DisciplineChanges);
        Assert.Equal((second.Id, "Hatha"), change);
    }

    [Fact]
    public void Choosing_By_Hand_Clears_The_Discipline_Of_An_Existing_Step()
    {
        var pathId = Guid.NewGuid();
        var step = new PathStepDto(Guid.NewGuid(), 1, "First", null, false, "Vinyasa");
        _learningPathClient.SeedForEdit(pathId, [step]);

        var cut = RenderEditPage(pathId);
        cut.Find(".lpe-step-closing .seg-item:contains('By hand')").Click();
        cut.Find("form").Submit();

        Assert.Equal((step.Id, (string?)null), Assert.Single(_learningPathClient.DisciplineChanges));
    }

    // D52-J4, board LearningPlanStepSeries: «Серією» offers the owner's series of the step's discipline, and the chosen one is saved on the step.
    [Fact]
    public void A_Step_Bound_To_A_Series_Offers_Only_The_Series_Of_Its_Discipline_And_Saves_The_Choice()
    {
        var pathId = Guid.NewGuid();
        var step = new PathStepDto(Guid.NewGuid(), 1, "Sun salutations", null, false, "Vinyasa");
        _learningPathClient.SeedForEdit(pathId, [step]);
        _series.Add("Vinyasa morning", "mon 08:00", "Vinyasa");
        var vinyasa = _series.Add("Vinyasa evening", "tue, thu 19:00", "Vinyasa");
        _series.Add("Hatha morning", "wed 08:00", "Hatha");

        var cut = RenderEditPage(pathId);
        Assert.Equal("true", cut.Find(".lpe-step-closing .seg-item:contains('By discipline')").GetAttribute("aria-checked"));
        cut.Find(".lpe-step-closing .seg-item:contains('By series')").Click();

        Assert.Contains("Vinyasa evening", cut.Markup);
        Assert.Contains("tue, thu 19:00", cut.Markup);
        Assert.DoesNotContain("Hatha morning", cut.Markup);
        Assert.Contains("a class of this series", cut.Find("[data-testid=plan-step-closing-hint]").TextContent);

        cut.Find(".lpe-step-closing button:contains('Vinyasa evening')").Click();
        cut.Find("form").Submit();

        Assert.Equal((step.Id, (Guid?)vinyasa), Assert.Single(_learningPathClient.SeriesChanges));
        Assert.Empty(_learningPathClient.DisciplineChanges);
    }

    // The owner's only series is shown as a fact (TS-001 §4.2) and is the step's without a further tap.
    [Fact]
    public void A_New_Step_Bound_To_The_Only_Series_Is_Added_With_Its_Discipline_Then_Bound()
    {
        var vinyasa = _series.Add("Vinyasa evening", "tue, thu 19:00", "Vinyasa");
        var cut = RenderEmptyPlan();
        cut.Find("button:contains('Add step')").Click();
        cut.Find("input[name=lpe-step-title-0]").Change("First class");
        cut.Find(".lpe-step-closing .seg-item:contains('By series')").Click();
        Assert.Contains("Vinyasa evening", cut.Find(".lpe-step-closing .op-static-value").TextContent);
        cut.Find("form").Submit();

        Assert.Equal("Vinyasa", Assert.Single(_learningPathClient.AddedDisciplines));
        Assert.Equal(vinyasa, Assert.Single(_learningPathClient.SeriesChanges).SeriesId);
    }

    [Fact]
    public void A_Step_Bound_To_A_Series_Shows_It_And_Choosing_By_Discipline_Unbinds_It()
    {
        var pathId = Guid.NewGuid();
        var vinyasa = _series.Add("Vinyasa evening", "tue, thu 19:00", "Vinyasa");
        var step = new PathStepDto(Guid.NewGuid(), 1, "Sun salutations", null, false, "Vinyasa", vinyasa);
        _learningPathClient.SeedForEdit(pathId, [step]);

        var cut = RenderEditPage(pathId);
        Assert.Equal("true", cut.Find(".lpe-step-closing .seg-item:contains('By series')").GetAttribute("aria-checked"));

        cut.Find(".lpe-step-closing .seg-item:contains('By discipline')").Click();
        cut.Find("form").Submit();

        Assert.Equal((step.Id, (Guid?)null), Assert.Single(_learningPathClient.SeriesChanges));
        Assert.Empty(_learningPathClient.DisciplineChanges);
    }

    // #6305, DEC-146 (item 5 is DEC-154's) — the teacher route authors a plan owned by the signed-in actor, with no studio at all.
    [Fact]
    public void TeacherRoute_Creates_A_Plan_Owned_By_The_Signed_In_Actor_And_Stays_On_Its_Own_Route()
    {
        var actorId = Guid.NewGuid();
        var cut = RenderTeacherPage(actorId);

        cut.Find("input[name=lp-title]").Change("Breath daily");
        cut.Find("form").Submit();

        Assert.Equal(PlanOwner.Practitioner(PlatformActorId.From(actorId)), _learningPathClient.LastCreatedOwner);
        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith($"/practitioner/learning-paths/{_learningPathClient.LastCreatedId}", nav.Uri);
    }

    // Board MyStudentCardPlans (#12528): «Скласти особистий план» on a student's card opens the new plan with «Одному учню» set to that student —
    // only one of the teacher's own students; any other id leaves «Усім». The people client answers only the CLIENTS relation, as «Мої учні» reads it:
    // the picker asked for `Students`, got nothing on staging, and this test, answering any query, could not see it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TeacherRoute_AStudentFromTheCard_PresetsTheOneStudentPlan_OnlyForTheTeachersOwnStudent(bool ownStudent)
    {
        var actorId = Guid.NewGuid();
        var student = new PlatformActorId(Guid.NewGuid());
        var row = new PersonRowDto(student, "Olena Koval", null, PersonRelation.Client, false, false, true,
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 1, [], Source: PersonSource.InPerson);
        AnswerClientsOnly(teacher: [row]);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo($"/practitioner/learning-paths/new?student={(ownStudent ? student.Value : Guid.NewGuid())}");

        var cut = RenderTeacherPage(actorId);
        cut.Find("input[name=lp-title]").Change("English B1");
        cut.Find("form").Submit();

        Assert.True(_learningPathClient.Created);
        Assert.Equal(ownStudent ? EnrollmentSubject.OfActor(student) : null, _learningPathClient.LastCreatedPlan!.Value.Audience);
    }

    // «Прибрати зі списку» takes a person off «Мої учні»; the picker offers the same people, so a hidden one is not preset.
    [Fact]
    public void TeacherRoute_AStudentHiddenFromTheList_IsNotPreset()
    {
        var student = new PlatformActorId(Guid.NewGuid());
        var hidden = new PersonRowDto(student, "Olena Koval", null, PersonRelation.Client, IsHidden: true, false, true,
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 1, [], Source: PersonSource.InPerson);
        AnswerClientsOnly(teacher: [hidden]);
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/practitioner/learning-paths/new?student={student.Value}");

        var cut = RenderTeacherPage(Guid.NewGuid());
        cut.Find("input[name=lp-title]").Change("English B1");
        cut.Find("form").Submit();

        Assert.Null(_learningPathClient.LastCreatedPlan!.Value.Audience);
    }

    // A space's personal plan chooses among the space's clients; `GetSpacePeopleAsync` returns rows only for the CLIENTS relation, so the picker must ask for it.
    [Fact]
    public void StudioRoute_OneStudent_OffersTheSpacesClients()
    {
        var clientId = Guid.NewGuid();
        var client = new PersonRowDto(default, "Maria Stand", null, PersonRelation.Client, false, false, false,
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 1, [], ClientId: clientId, IsUnlinked: true, Source: PersonSource.InPerson);
        AnswerClientsOnly(space: [client]);

        var cut = RenderPage();
        cut.FindAll(".seg-item").First(b => b.TextContent.Trim() == "One student").Click();

        var offered = Assert.Single(cut.FindComponent<FlowOS.Web.Components.Shared.LearningPlanNewFields>().Instance.StudentOptions);
        Assert.Equal((clientId, "Maria Stand"), (offered.Value, offered.Label));
    }

    private void AnswerClientsOnly(IReadOnlyList<PersonRowDto>? teacher = null, IReadOnlyList<PersonRowDto>? space = null)
    {
        var people = Services.GetRequiredService<IPeopleClient>();
        if (teacher is not null)
            people.GetTeacherPeopleAsync(Arg.Any<PlatformActorId>(), Arg.Is<PeopleQuery>(q => q.Relation == PeopleRelationFilter.Clients), Arg.Any<CancellationToken>())
                .Returns(new PeoplePageDto(teacher, teacher.Count, new PeopleCountsDto(teacher.Count, 0, 0, 0, 0)));
        if (space is not null)
            people.GetSpacePeopleAsync(Arg.Any<TenantId>(), Arg.Is<PeopleQuery>(q => q.Relation == PeopleRelationFilter.Clients), Arg.Any<CancellationToken>())
                .Returns(new PeoplePageDto(space, space.Count, new PeopleCountsDto(space.Count, 0, 0, 0, 0)));
    }

    [Fact]
    public void TeacherRoute_Lesson_Picker_Lists_Only_The_Teachers_Own_Pages()
    {
        // Two per owner: with a single option the picker renders as a static fact, not a list of labels.
        _stepContent.StudioPages.AddRange([new(Guid.NewGuid(), "Studio timetable page"), new(Guid.NewGuid(), "Studio prices page")]);
        _stepContent.TeacherPages.AddRange([new(Guid.NewGuid(), "My breathing lesson"), new(Guid.NewGuid(), "My posture lesson")]);
        var actorId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        _learningPathClient.SeedForEdit(planId, []);
        var cut = RenderTeacherPage(actorId, planId);

        cut.Find("button:contains('Add step')").Click();

        Assert.Equal(PlanOwner.Practitioner(PlatformActorId.From(actorId)), _stepContent.AskedFor);
        Assert.Contains("My breathing lesson", cut.Markup);
        Assert.DoesNotContain("Studio timetable page", cut.Markup);
    }

    [Fact]
    public void StudioRoute_Lesson_Picker_Asks_For_The_Studios_Pages()
    {
        // Two per owner: with a single option the picker renders as a static fact, not a list of labels.
        _stepContent.StudioPages.AddRange([new(Guid.NewGuid(), "Studio timetable page"), new(Guid.NewGuid(), "Studio prices page")]);
        _stepContent.TeacherPages.AddRange([new(Guid.NewGuid(), "My breathing lesson"), new(Guid.NewGuid(), "My posture lesson")]);
        var cut = RenderEmptyPlan();

        cut.Find("button:contains('Add step')").Click();

        Assert.Equal(PlanOwnerKind.Studio, _stepContent.AskedFor?.Kind);
        Assert.Contains("Studio timetable page", cut.Markup);
        Assert.DoesNotContain("My breathing lesson", cut.Markup);
    }

    // A teacher with no studio is the case this slice exists for: the tenant claim is absent, and the
    // teacher route must not read that as forbidden the way the studio route does.
    [Fact]
    public void TeacherRoute_Without_An_Actor_Claim_Is_Forbidden()
    {
        var cut = RenderTeacherPage(actorId: null);

        Assert.Contains("Sign in as a teacher", cut.Markup);
    }

    // Review of #6305: the create landed and the first step with it, then the second step was refused (a
    // lesson outside the owner's scope). Fixing that step and saving again must not add the first twice.
    [Fact]
    public void A_Step_Refused_On_Save_Does_Not_Duplicate_The_Steps_That_Landed_On_The_Next_Save()
    {
        _learningPathClient.RefuseStepTitled = "Bad lesson";
        var cut = RenderEmptyPlan();
        cut.Find("button:contains('Add step')").Click();
        cut.Find("input[name=lpe-step-title-0]").Change("Intro class");
        cut.Find("button:contains('Add step')").Click();
        cut.Find("input[name=lpe-step-title-1]").Change("Bad lesson");
        cut.Find("form").Submit();

        Assert.Contains("not one of your pages", cut.Markup);
        _learningPathClient.RefuseStepTitled = null;
        cut.Find("form").Submit();

        Assert.Equal(["Intro class", "Bad lesson"], _learningPathClient.AddedSteps.Select(s => s.Title));
    }

    // A plan that exists with no steps: the steps live on the plan's own page now, the create form asks only for the name, discipline, form and audience (board LearningPlanNew).
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderEmptyPlan()
    {
        var id = Guid.NewGuid();
        _learningPathClient.SeedForEdit(id, []);
        return RenderEditPage(id);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderTeacherPage(Guid? actorId, Guid? planId = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, "Teacher"),
            new(ClaimTypes.Role, FlowOSRoles.Teacher),
        };
        if (actorId is not null)
            claims.Add(new Claim(FlowClaimTypes.PlatformActorId, actorId.Value.ToString()));
        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PractitionerLearningPathPage>(p => p.Add(x => x.Id, planId)));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderEditPage(Guid id)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, "Admin"),
            new(ClaimTypes.Role, FlowOSRoles.Host),
            new("tenant_id", Guid.NewGuid().ToString()),
        };
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateLearningPathPage>(p => p.Add(x => x.Id, id)));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(bool includeTenant = true)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, "Admin"),
            new(ClaimTypes.Role, FlowOSRoles.Host)
        };
        if (includeTenant)
            claims.Add(new Claim("tenant_id", Guid.NewGuid().ToString()));

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateLearningPathPage>());
    }

    // The owner-scoped lesson source (#6305): records which owner the editor asked for, and serves a
    // different page list per owner kind so a test can tell whose pages the picker shows.
    private sealed class FakePlanSeries : IPlanSeriesClient
    {
        private readonly List<PlanSeriesOption> _options = [];

        public Guid Add(string title, string when, string discipline)
        {
            var id = Guid.NewGuid();
            _options.Add(new PlanSeriesOption(id, title, when, [discipline]));
            return id;
        }

        public Task<IReadOnlyList<PlanSeriesOption>> GetAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, string? discipline, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PlanSeriesOption>>(_options);
    }

    private sealed class FakeStepContent : ILearningPathStepContent
    {
        public PlanOwner? AskedFor { get; private set; }
        public List<StepContentOption> StudioPages { get; } = [];
        public List<StepContentOption> TeacherPages { get; } = [];

        public Task<IReadOnlyList<StepContentOption>> GetPublishedAsync(PlanOwner owner, CancellationToken cancellationToken)
        {
            AskedFor = owner;
            return Task.FromResult<IReadOnlyList<StepContentOption>>(
                owner.Kind == PlanOwnerKind.Studio ? StudioPages : TeacherPages);
        }

        public Task<bool> IsInScopeAsync(PlanOwner owner, Guid contentPageId, CancellationToken cancellationToken)
            => Task.FromResult(true);
    }

    private sealed class FakeLearningPathClient : ILearningPathClient
    {
        public bool ThrowOnCreate { get; set; }
        public string? RefuseStepTitled { get; set; }
        public bool Created { get; private set; }
        public Guid LastCreatedId { get; private set; }
        public FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner? LastCreatedOwner { get; private set; }
        public string? LastCreatedSlug { get; private set; }
        public List<(string Title, Guid? ContentPageId, bool IsRequired)> AddedSteps { get; } = [];
        public List<string?> AddedDisciplines { get; } = [];
        public List<(Guid StepId, string? Discipline)> DisciplineChanges { get; } = [];
        public List<(Guid StepId, Guid? SeriesId)> SeriesChanges { get; } = [];
        public List<Guid> RemovedStepIds { get; } = [];
        public List<IReadOnlyList<Guid>> ReorderCalls { get; } = [];

        // Edit-mode seed: GetAsync returns this for a matching id, and every mutation below reads/writes it.
        public Guid? SeededPathId { get; set; }
        public string? SeededDiscipline { get; set; }
        public string SeededForm { get; set; } = nameof(PathForm.Steps);
        public bool SeededLocked { get; set; }
        public EnrollmentSubject? SeededAudience { get; set; }
        public List<LearningPathEnrollmentView> SeededStudents { get; } = [];

        public Task<IReadOnlyList<LearningPathEnrollmentView>> GetPlanStudentsAsync(PlanOwner owner, Guid pathId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<LearningPathEnrollmentView>>(SeededStudents);

        public Task<IReadOnlyDictionary<Guid, string>> GetAudienceNamesAsync(PlanOwner owner, IReadOnlyCollection<EnrollmentSubject> audiences, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyDictionary<Guid, string>>(audiences.ToDictionary(a => a.Id, _ => "Olga Koval"));
        private List<PathStepDto> _steps = [];

        public void SeedForEdit(Guid pathId, IReadOnlyList<PathStepDto> steps)
        {
            SeededPathId = pathId;
            _steps = [.. steps];
        }

        public Task<PublishedLearningPathDto?> GetPublishedAsync(TenantId tenantId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PagedResult<LearningPathListItemDto>> GetTenantPathsAsync(
            TenantId tenantId, LearningPathStatus? statusFilter, PageRequest page, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PagedResult<LearningPathListItemDto>> GetOwnedPathsAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, LearningPathStatus? statusFilter, PageRequest page, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<LearningPathEnrollmentView>> GetEnrollmentsForPathAsync(
            TenantId tenantId, Guid learningPathId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<LearningPathDetailDto?> GetAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid id, CancellationToken cancellationToken)
        {
            if (SeededPathId != id) return Task.FromResult<LearningPathDetailDto?>(null);
            return Task.FromResult<LearningPathDetailDto?>(new LearningPathDetailDto(
                id, "yoga-for-beginners", "Yoga for beginners", "Draft",
                Stamp, Stamp, null, _steps,
                Form: SeededForm, Levels: SeededForm == nameof(PathForm.Levels) ? ["A", "B"] : null, HoursGoalMinutes: SeededForm == nameof(PathForm.Hours) ? 600 : null,
                IsFormLocked: SeededLocked, DisciplineKey: SeededDiscipline, Audience: SeededAudience));
        }

        public (FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathFormSpec Form, FlowOS.Modules.LearningPaths.Domain.ValueObjects.EnrollmentSubject? Audience)? LastCreatedPlan { get; private set; }
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> CreateAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, string slug, string title, FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathFormSpec form, FlowOS.Modules.LearningPaths.Domain.ValueObjects.EnrollmentSubject? audience, string? disciplineKey, string? secondDisciplineKey, CancellationToken cancellationToken)
        {
            LastCreatedPlan = (form, audience);
            LastDisciplines = (disciplineKey, secondDisciplineKey);
            return CreateAsync(owner, slug, title, cancellationToken);
        }
        public (string? First, string? Second)? LastDisciplines { get; private set; }
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> SetDisciplinesAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, string? disciplineKey, string? secondDisciplineKey, CancellationToken cancellationToken)
        {
            LastDisciplines = (disciplineKey, secondDisciplineKey);
            return Task.FromResult(new LearningPathDetailDto(pathId, "x", "x", "Draft", Stamp, Stamp, null, _steps));
        }
        public List<(Guid EnrollmentId, int ToLevelIndex)> Raises { get; } = [];

        public Task RaiseLevelAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid enrollmentId, int toLevelIndex, CancellationToken cancellationToken)
        {
            Raises.Add((enrollmentId, toLevelIndex));
            return Task.CompletedTask;
        }

        public (PathFormSpec Form, int Calls)? LastFormChange { get; private set; }
        public Task<FlowOS.Modules.LearningPaths.Application.Queries.LearningPathDetailDto> ChangeFormAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathFormSpec form, CancellationToken cancellationToken)
        {
            LastFormChange = (form, (LastFormChange?.Calls ?? 0) + 1);
            return Task.FromResult(new LearningPathDetailDto(pathId, "x", "x", "Draft", Stamp, Stamp, null, _steps, Form: form.Form.ToString(), Levels: form.Levels, HoursGoalMinutes: form.HoursGoalMinutes));
        }
        public Task<LearningPathDetailDto> CreateAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, string slug, string title, CancellationToken cancellationToken)
        {
            if (ThrowOnCreate) throw new InvalidOperationException("Unexpected error occurred.");
            Created = true;
            LastCreatedOwner = owner;
            LastCreatedId = Guid.NewGuid();
            LastCreatedSlug = slug;
            return Task.FromResult(new LearningPathDetailDto(
                LastCreatedId, slug, title, "Draft", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, _steps));
        }

        public Task<LearningPathDetailDto> AddStepAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, string title, Guid? contentPageId, bool isRequired,
            string? disciplineKey, CancellationToken cancellationToken)
        {
            AddedDisciplines.Add(disciplineKey);
            return AddStepAsync(owner, pathId, title, contentPageId, isRequired, cancellationToken);
        }

        public Task<LearningPathDetailDto> AddStepAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, string title, Guid? contentPageId, bool isRequired,
            CancellationToken cancellationToken)
        {
            if (title == RefuseStepTitled)
                throw new InvalidOperationException("learning_path.step_content_out_of_scope");
            AddedSteps.Add((title, contentPageId, isRequired));
            _steps.Add(new PathStepDto(Guid.NewGuid(), _steps.Count + 1, title, contentPageId, isRequired));
            return Task.FromResult(new LearningPathDetailDto(
                pathId, "yoga-for-beginners", "Yoga for beginners", "Draft",
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, _steps));
        }

        public Task<LearningPathDetailDto> SetStepDisciplineAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, Guid stepId, string? disciplineKey, CancellationToken cancellationToken)
        {
            DisciplineChanges.Add((stepId, disciplineKey));
            _steps = [.. _steps.Select(s => s.Id == stepId ? s with { DisciplineKey = disciplineKey } : s)];
            return Task.FromResult(new LearningPathDetailDto(
                pathId, "yoga-for-beginners", "Yoga for beginners", "Draft",
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, null, _steps));
        }

        public Task<LearningPathDetailDto> SetStepSeriesAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, Guid stepId, Guid? seriesId, CancellationToken cancellationToken)
        {
            SeriesChanges.Add((stepId, seriesId));
            _steps = [.. _steps.Select(s => s.Id == stepId ? s with { SeriesId = seriesId } : s)];
            return Task.FromResult(new LearningPathDetailDto(
                pathId, "yoga-for-beginners", "Yoga for beginners", "Draft",
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, null, _steps));
        }

        public Task<LearningPathDetailDto> RemoveStepAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, Guid stepId, CancellationToken cancellationToken)
        {
            RemovedStepIds.Add(stepId);
            _steps = [.. _steps.Where(s => s.Id != stepId)];
            return Task.FromResult(new LearningPathDetailDto(
                pathId, "yoga-for-beginners", "Yoga for beginners", "Draft",
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, _steps));
        }

        public Task<LearningPathDetailDto> ReorderStepsAsync(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, IReadOnlyList<Guid> orderedStepIds, CancellationToken cancellationToken)
        {
            ReorderCalls.Add(orderedStepIds);
            _steps = [.. orderedStepIds.Select((id, i) => _steps.First(s => s.Id == id) with { Order = i + 1 })];
            return Task.FromResult(new LearningPathDetailDto(
                pathId, "yoga-for-beginners", "Yoga for beginners", "Draft",
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, _steps));
        }

        public Task<LearningPathDetailDto> PublishAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<LearningPathDetailDto> UnpublishAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<LearningPathDetailDto> ArchiveAsync(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, Guid pathId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        // #5246 — EnrollmentDetail's read-only step list; not exercised by this editor-focused fake.
        public Task<IReadOnlyList<PublishedStepDto>?> GetStepsAsync(PlanOwner owner, Guid learningPathId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}

using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.LearningPaths.Domain;

public class PathFormTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PlanOwner Owner = PlanOwner.Studio(Tenant);
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 9, 0, 0, TimeSpan.Zero);

    private static LearningPath Published(PathFormSpec? form = null)
    {
        var path = LearningPath.Create(Owner, "path", "Path", Now, form);
        path.AddStep("Step 1", null, isRequired: true, Now);
        path.Publish(Now);
        return path;
    }

    private static PathFormSpec ThreeLevels() => PathFormSpec.Levelled(["Початковий", "Базовий", "Середній"]);

    private static Enrollment Enrol(LearningPath path) => Enrollment.Enrol(path, EnrollmentSubject.OfClient(Guid.NewGuid()), Now);

    private static string Refusal(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    // ─── the plan ────────────────────────────────────────────────────────────

    [Fact]
    public void Create_WithoutAForm_IsAStepsPlan()
    {
        var path = LearningPath.Create(Owner, "path", "Path", Now);

        Assert.Equal(PathForm.Steps, path.Form);
        Assert.Empty(path.Levels);
        Assert.Null(path.HoursGoalMinutes);
        Assert.False(path.IsFormLocked);
    }

    [Fact]
    public void Create_WithLevels_KeepsThemInOrder()
    {
        var path = LearningPath.Create(Owner, "path", "Path", Now, ThreeLevels());

        Assert.Equal(PathForm.Levels, path.Form);
        Assert.Equal(["Початковий", "Базовий", "Середній"], path.Levels);
    }

    [Fact]
    public void Create_WithAnHoursGoal_KeepsTheGoalInMinutes()
    {
        var path = LearningPath.Create(Owner, "path", "Path", Now, PathFormSpec.Hourly(40 * 60));

        Assert.Equal(PathForm.Hours, path.Form);
        Assert.Equal(2400, path.HoursGoalMinutes);
    }

    [Fact]
    public void ChangeForm_BeforeTheFirstEnrolment_Changes()
    {
        var path = Published();

        path.ChangeForm(ThreeLevels(), Now.AddHours(1));

        Assert.Equal(PathForm.Levels, path.Form);
        Assert.Equal(3, path.Levels.Count);
        Assert.Equal(Now.AddHours(1), path.UpdatedAt);
    }

    [Fact]
    public void ChangeForm_FromLevelsToHours_DropsTheLevels()
    {
        var path = Published(ThreeLevels());

        path.ChangeForm(PathFormSpec.Hourly(600), Now);

        Assert.Equal(PathForm.Hours, path.Form);
        Assert.Empty(path.Levels);
        Assert.Equal(600, path.HoursGoalMinutes);
    }

    [Fact]
    public void ChangeForm_AfterTheFirstEnrolment_IsRefusedWithATypedError()
    {
        var path = Published();
        Enrol(path);

        Assert.Equal("learning_path.form_locked", Refusal(() => path.ChangeForm(ThreeLevels(), Now)));
        Assert.Equal(PathForm.Steps, path.Form);
    }

    [Fact]
    public void TheFirstEnrolment_LocksTheForm_AndAnArchivedOrWithdrawnOneDoesNotUnlockIt()
    {
        var path = Published();
        var enrollment = Enrol(path);
        Assert.True(path.IsFormLocked);
        Assert.Equal(Now, path.FirstEnrolledAt);

        enrollment.Withdraw(Now);

        Assert.True(path.IsFormLocked);
        Assert.Equal("learning_path.form_locked", Refusal(() => path.ChangeForm(PathFormSpec.Hourly(60), Now)));
    }

    [Fact]
    public void ASecondEnrolment_DoesNotMoveWhenTheFormWasFixed()
    {
        var path = Published();
        Enrol(path);

        Enrollment.Enrol(path, EnrollmentSubject.OfClient(Guid.NewGuid()), Now.AddDays(1));

        Assert.Equal(Now, path.FirstEnrolledAt);
    }

    // ─── what a form needs ───────────────────────────────────────────────────

    [Fact]
    public void Levels_NeedAtLeastTwoNames()
        => Assert.Equal("learning_path.levels_required", Refusal(() => PathFormSpec.Levelled(["Один"])));

    [Fact]
    public void Levels_RefuseABlankName_AndANameThatIsTooLong()
    {
        Assert.Equal("learning_path.level_name_invalid", Refusal(() => PathFormSpec.Levelled(["Базовий", "  "])));
        Assert.Equal("learning_path.level_name_invalid", Refusal(() => PathFormSpec.Levelled(["Базовий", new string('я', PathFormSpec.MaxLevelNameLength + 1)])));
    }

    [Fact]
    public void Levels_RefuseTheSameNameTwice_IgnoringCaseAndSpaces()
        => Assert.Equal("learning_path.level_name_duplicate", Refusal(() => PathFormSpec.Levelled(["Базовий", " базовий "])));

    [Fact]
    public void Levels_RefuseMoreThanTheMaximum()
        => Assert.Equal(
            "learning_path.too_many_levels",
            Refusal(() => PathFormSpec.Levelled(Enumerable.Range(1, PathFormSpec.MaxLevels + 1).Select(i => $"Рівень {i}"))));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(PathFormSpec.MaxHoursGoalMinutes + 1)]
    public void Hours_NeedAGoalInRange(int goal)
        => Assert.Equal("learning_path.hours_goal_out_of_range", Refusal(() => PathFormSpec.Hourly(goal)));

    [Fact]
    public void AFormCarriesOnlyItsOwnData()
    {
        Assert.Equal("learning_path.form_data_mismatch", Refusal(() => PathFormSpec.Of(PathForm.Steps, ["Базовий", "Середній"], null)));
        Assert.Equal("learning_path.form_data_mismatch", Refusal(() => PathFormSpec.Of(PathForm.Steps, null, 60)));
        Assert.Equal("learning_path.form_data_mismatch", Refusal(() => PathFormSpec.Of(PathForm.Levels, ["Базовий", "Середній"], 60)));
        Assert.Equal("learning_path.form_data_mismatch", Refusal(() => PathFormSpec.Of(PathForm.Hours, ["Базовий"], 60)));
    }

    // ─── levels of an enrolment ──────────────────────────────────────────────

    [Fact]
    public void AnEnrolmentOnALevelsPlan_StartsAtTheFirstLevel()
    {
        var enrollment = Enrol(Published(ThreeLevels()));

        Assert.Equal(PathForm.Levels, enrollment.Form);
        Assert.Equal(3, enrollment.LevelCount);
        Assert.Equal(0, enrollment.LevelIndex);
    }

    [Fact]
    public void RaiseLevel_MovesUp_AndMayJumpSeveralLevels()
    {
        var enrollment = Enrol(Published(ThreeLevels()));

        enrollment.RaiseLevel(1);
        Assert.Equal(1, enrollment.LevelIndex);

        enrollment.RaiseLevel(2);
        Assert.Equal(2, enrollment.LevelIndex);
    }

    [Fact]
    public void RaiseLevel_NeverGoesDown_OrStaysPut()
    {
        var enrollment = Enrol(Published(ThreeLevels()));
        enrollment.RaiseLevel(2);

        Assert.Equal("enrollment.level_not_higher", Refusal(() => enrollment.RaiseLevel(1)));
        Assert.Equal("enrollment.level_not_higher", Refusal(() => enrollment.RaiseLevel(2)));
        Assert.Equal(2, enrollment.LevelIndex);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void RaiseLevel_RefusesALevelThePlanDoesNotHave(int target)
    {
        var enrollment = Enrol(Published(ThreeLevels()));

        Assert.Equal("enrollment.level_out_of_range", Refusal(() => enrollment.RaiseLevel(target)));
        Assert.Equal(0, enrollment.LevelIndex);
    }

    [Fact]
    public void RaiseLevel_OnAPlanWithoutLevels_IsRefused()
    {
        var enrollment = Enrol(Published());

        Assert.Null(enrollment.LevelIndex);
        Assert.Equal("enrollment.path_form_not_levels", Refusal(() => enrollment.RaiseLevel(1)));
    }

    [Fact]
    public void RaiseLevel_OnAnEnrolmentThatIsNoLongerActive_IsRefused()
    {
        var enrollment = Enrol(Published(ThreeLevels()));
        enrollment.Withdraw(Now);

        Assert.Equal("enrollment.not_active", Refusal(() => enrollment.RaiseLevel(1)));
    }

    // ─── hours of an enrolment ───────────────────────────────────────────────

    [Fact]
    public void RecordHours_AccumulatesTheMinutesOfEachClass()
    {
        var enrollment = Enrol(Published(PathFormSpec.Hourly(2400)));

        Assert.True(enrollment.RecordHours(Guid.NewGuid(), 90, Now));
        Assert.True(enrollment.RecordHours(Guid.NewGuid(), 60, Now.AddDays(1)));

        Assert.Equal(150, enrollment.HoursMinutes);
        Assert.Equal(2, enrollment.Hours.Count);
    }

    [Fact]
    public void RecordHours_CountsOneClassOnce()
    {
        var enrollment = Enrol(Published(PathFormSpec.Hourly(2400)));
        var occurrence = Guid.NewGuid();

        Assert.True(enrollment.RecordHours(occurrence, 90, Now));
        Assert.False(enrollment.RecordHours(occurrence, 90, Now.AddMinutes(5)));

        Assert.Equal(90, enrollment.HoursMinutes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-30)]
    [InlineData(Enrollment.MaxMinutesPerClass + 1)]
    public void RecordHours_NeedsAPositiveAmountOfMinutes(int minutes)
    {
        var enrollment = Enrol(Published(PathFormSpec.Hourly(2400)));

        Assert.Equal("enrollment.hours_minutes_out_of_range", Refusal(() => enrollment.RecordHours(Guid.NewGuid(), minutes, Now)));
        Assert.Equal(0, enrollment.HoursMinutes);
    }

    [Fact]
    public void RecordHours_OnAPlanThatDoesNotCountHours_IsRefused()
    {
        var enrollment = Enrol(Published(ThreeLevels()));

        Assert.Equal("enrollment.path_form_not_hours", Refusal(() => enrollment.RecordHours(Guid.NewGuid(), 60, Now)));
    }

    // DEC-444 (#10465) — an Hours plan is completed by its steps and its goal together, whichever comes second.
    [Fact]
    public void HoursPlan_StepsDoneBeforeTheGoal_StaysActive_UntilTheGoalIsReached()
    {
        var enrollment = Enrol(Published(PathFormSpec.Hourly(120)));
        enrollment.MarkStepComplete(enrollment.Progress[0].StepId, Now);
        enrollment.RecordHours(Guid.NewGuid(), 60, Now);
        Assert.Equal(EnrollmentStatus.Active, enrollment.Status);

        enrollment.RecordHours(Guid.NewGuid(), 60, Now.AddDays(1));

        Assert.Equal(EnrollmentStatus.Completed, enrollment.Status);
        Assert.Equal(Now.AddDays(1), enrollment.CompletedAt);
    }

    [Fact]
    public void HoursPlan_GoalReachedBeforeTheSteps_CompletesWithTheLastStep()
    {
        var enrollment = Enrol(Published(PathFormSpec.Hourly(60)));
        enrollment.RecordHours(Guid.NewGuid(), 90, Now);
        Assert.Equal(EnrollmentStatus.Active, enrollment.Status);

        enrollment.MarkStepComplete(enrollment.Progress[0].StepId, Now);

        Assert.Equal(EnrollmentStatus.Completed, enrollment.Status);
    }

    [Fact]
    public void RecordHours_OnACompletedEnrolment_StillCounts()
    {
        var enrollment = Enrol(Published(PathFormSpec.Hourly(60)));
        enrollment.MarkStepComplete(enrollment.Progress[0].StepId, Now);
        enrollment.RecordHours(Guid.NewGuid(), 60, Now);

        Assert.True(enrollment.RecordHours(Guid.NewGuid(), 60, Now));
        Assert.Equal(120, enrollment.HoursMinutes);
        Assert.Single(enrollment.DomainEvents.OfType<FlowOS.Modules.LearningPaths.Domain.Events.EnrollmentCompleted>());
    }

    [Fact]
    public void RecordHours_OnAWithdrawnEnrolment_IsRefused()
    {
        var enrollment = Enrol(Published(PathFormSpec.Hourly(2400)));
        enrollment.Withdraw(Now);

        Assert.Equal("enrollment.not_active", Refusal(() => enrollment.RecordHours(Guid.NewGuid(), 60, Now)));
    }
}

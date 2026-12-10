using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.LearningPaths.Domain;

public class PlanDisciplineTests
{
    private static readonly PlanOwner Owner = PlanOwner.Studio(TenantId.New());
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Now.AddHours(1);

    private static LearningPath Plan()
    {
        var path = LearningPath.Create(Owner, "plan", "Plan", Now);
        path.AddStep("Step 1", null, null, isRequired: true, Now);
        path.Publish(Now);
        return path;
    }

    private static string Refusal(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Fact]
    public void ANewPlan_HasNoDiscipline()
    {
        var path = Plan();

        Assert.Null(path.DisciplineKey);
        Assert.Null(path.SecondDisciplineKey);
    }

    [Fact]
    public void OneDiscipline_IsKept_TrimmedAndStamped()
    {
        var path = Plan();

        path.SetDisciplines("  yoga ", null, Later);

        Assert.Equal("yoga", path.DisciplineKey);
        Assert.Null(path.SecondDisciplineKey);
        Assert.Equal(Later, path.UpdatedAt);
    }

    [Fact]
    public void ASecondDiscipline_IsKeptBesideTheFirst()
    {
        var path = Plan();

        path.SetDisciplines("yoga", "pilates", Later);

        Assert.Equal("yoga", path.DisciplineKey);
        Assert.Equal("pilates", path.SecondDisciplineKey);
    }

    [Fact]
    public void ABlankDiscipline_ClearsBoth()
    {
        var path = Plan();
        path.SetDisciplines("yoga", "pilates", Later);

        path.SetDisciplines(" ", null, Later);

        Assert.Null(path.DisciplineKey);
        Assert.Null(path.SecondDisciplineKey);
    }

    [Fact]
    public void ASecondWithoutAFirst_IsRefused()
        => Assert.Equal("learning_path.second_discipline_needs_first", Refusal(() => Plan().SetDisciplines(null, "pilates", Later)));

    [Fact]
    public void TheSameDisciplineTwice_IsRefused_WhateverTheCase()
        => Assert.Equal("learning_path.disciplines_must_differ", Refusal(() => Plan().SetDisciplines("yoga", "YOGA", Later)));

    [Fact]
    public void ATooLongKey_IsRefused()
        => Assert.Equal("learning_path.step_discipline_too_long", Refusal(() => Plan().SetDisciplines(new string('y', PathStep.MaxDisciplineKeyLength + 1), null, Later)));

    [Fact]
    public void AfterTheFirstEnrolment_TheDisciplinesAreFixed()
    {
        var path = Plan();
        path.SetDisciplines("yoga", null, Later);
        Enrollment.Enrol(path, EnrollmentSubject.OfClient(Guid.NewGuid()), Later);

        Assert.Equal("learning_path.discipline_locked", Refusal(() => path.SetDisciplines("pilates", null, Later)));
        Assert.Equal("yoga", path.DisciplineKey);
    }
}

// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.LearningPaths.Domain;

// D52-J4, board LearningPlanStepSeries (DEC-246 D20-L3): a step bound to a series closes only by an attended class of that series.
public class StepSeriesTests
{
    private static readonly PlanOwner Owner = PlanOwner.Studio(TenantId.New());
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Series = Guid.NewGuid();

    private static (LearningPath Path, Enrollment Enrollment) Enrolled(Guid? series)
    {
        var path = LearningPath.Create(Owner, "plan", "Plan", Now);
        path.AddStep("Sun salutations", null, null, isRequired: true, Now, disciplineKey: "Vinyasa", seriesId: series);
        path.Publish(Now);
        var enrollment = Enrollment.Enrol(path, EnrollmentSubject.OfClient(Guid.NewGuid()), Now);
        return (path, enrollment);
    }

    [Fact]
    public void AClassOfTheSeries_ClosesTheStep()
    {
        var (path, enrollment) = Enrolled(Series);

        var closed = enrollment.CompleteStepForAttendance(path.Steps, "Vinyasa", Guid.NewGuid(), Now, Series);

        Assert.Equal(path.Steps[0].Id, closed);
    }

    [Fact]
    public void AClassOfTheSameDisciplineOutsideTheSeries_DoesNotCloseIt()
    {
        var (path, enrollment) = Enrolled(Series);

        Assert.Null(enrollment.CompleteStepForAttendance(path.Steps, "Vinyasa", Guid.NewGuid(), Now, Guid.NewGuid()));
        Assert.Null(enrollment.CompleteStepForAttendance(path.Steps, "Vinyasa", Guid.NewGuid(), Now, seriesId: null));
    }

    // The control: the same step with no series closes by its discipline, from any class of it.
    [Fact]
    public void AStepWithNoSeries_StillClosesByItsDiscipline()
    {
        var (path, enrollment) = Enrolled(series: null);

        Assert.Equal(path.Steps[0].Id, enrollment.CompleteStepForAttendance(path.Steps, "vinyasa", Guid.NewGuid(), Now, Guid.NewGuid()));
    }

    [Fact]
    public void UnbindingTheSeries_FallsBackToTheDiscipline()
    {
        var (path, _) = Enrolled(Series);

        path.SetStepSeries(path.Steps[0].Id, null, Now.AddHours(1));

        Assert.Null(path.Steps[0].SeriesId);
        Assert.Equal("Vinyasa", path.Steps[0].DisciplineKey);
        Assert.Equal(Now.AddHours(1), path.UpdatedAt);
    }

    [Fact]
    public void AnEmptySeriesId_IsRefused()
    {
        var (path, _) = Enrolled(series: null);

        Assert.Equal("learning_path.step_series_invalid",
            Assert.Throws<InvalidOperationException>(() => path.SetStepSeries(path.Steps[0].Id, Guid.Empty, Now)).Message);
    }
}
